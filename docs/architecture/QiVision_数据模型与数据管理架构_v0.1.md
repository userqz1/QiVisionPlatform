# QiVision 数据模型与数据管理架构

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | **Gate A所需DM-1～DM-16全部批准；OD-1仍开放，禁止生产Artifact自动物理删除** |
| 日期 | 2026-08-12 |
| 规格定位 | 跨模块数据生命周期、内存、持久化、索引、保留与 Replay 架构 |
| 上游规格 | [总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md) · [Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md) |
| 关联规格 | [模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md) · [3D Viewer 架构与验证方案](./QiVision_3D_Viewer架构与验证方案_v0.1.md) · [Gate A 实施准备](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md) |

> 本文回答“平台数据如何产生、拥有、流转、落盘、查询、保留、删除和 Replay”。Data Contract 继续回答“数据表示什么”。本文不冻结 C ABI 结构体、共享内存布局、数据库产品或录制文件编码。

---

## 1. 结论摘要

QiVision 的数据管理采用以下主线：

```text
生产者私有可写 Buffer
  → Seal / Publish
不可变 DataObject（DataHeader + PayloadRef）
  → 有界的工作流数据边
消费者只读 View / Lease
  ├── 派生新 DataObject
  ├── 非阻塞复制到独立 Preview Pool
  └── 按 Recording Policy 进入独立 Recording Staging Pool

持久化时：
DataObject occurrence
  → Artifact Store（大载荷）
  → ArtifactRef
  → RunRecord / Recording Manifest / Catalog（元数据与引用）
```

五条总原则：

1. **发布后不可变**：算法不得原地修改已经发布的数据；变换产生新 `data_id`。
2. **身份不等于地址**：`data_id` 是逻辑身份，不是指针、Buffer Handle、文件名或内容哈希。
3. **热路径不经过数据库和全局 Data Manager**：工作流边直接传受控句柄/视图。
4. **生产、预览和录制资源隔离**：Preview 或磁盘变慢不得通过 Buffer Pool 隐式拖住生产。
5. **大数据落 Artifact，记录存引用**：RunRecord 和 Catalog 不存图像/点云 BLOB。

---

## 2. 本规格不是“第六项长期契约”

本文是跨切面架构规格，不新增一个所有组件都要依赖的巨型契约。具体公共语义仍归属于既有五项长期契约：

| 内容 | 权威归属 |
|---|---|
| 单位、坐标、时间、lineage、逻辑类型 | Data Contract |
| `DataRef`逻辑身份与lineage引用语义 | Data Contract；本文只定义生命周期中的用途 |
| Buffer Handle、Map/Unmap、物理布局 | SDK Interface / Plugin ABI |
| `BufferRef`字段布局与跨进程表示 | SDK Interface / Plugin ABI；本文只冻结有限作用域和安全回收不变量 |
| `ArtifactRef`持久化定位与完整性语义 | 本规格；Recording Format / Platform Protocol冻结各自编码 |
| 跨进程描述符、传输、订阅和能力协商 | Platform Protocol |
| Project/Recipe/Deployment 中的资源引用 | Project/Recipe Contract |
| 工作流边的交付、取消和背压语义 | Workflow Contract |
| `ExternalEffectRecord`状态与Sink确认能力 | Workflow Contract / Plugin Contract；RunRecord Schema持久化，Platform Protocol发布 |
| `RequiredEvidenceGapAfterActuation`处置映射 | Project/Recipe Contract / Workflow Contract；Platform Protocol发布 |
| 录制包布局、索引和迁移 | Recording Format Specification（待建立） |

本文的作用是确保这些下游规格不会各自发明冲突的生命周期与持久化规则。

---

## 3. 核心概念与标识

### 3.1 `DataObject`

逻辑结构：

```text
DataObject
├── header: DataHeader
└── body
    ├── inline_fields       小型、类型定义的值/结果字段
    └── payloads[]: PayloadRef
```

- `DataHeader` 的权威字段由 Data Contract 定义；
- `PayloadRef` 表示一个或多个图像平面、点云属性或表格列的受控载荷引用；
- 一个 `DataObject` 可以没有大载荷，例如 `MeasurementResult`；
- 发布后的 Header、metadata 和 Payload 逻辑内容全部不可变；
- 物理 Buffer 可以池化复用，但只有在所有合法访问作用域结束后才能复用。

### 3.2 标识不能混用

| 标识 | 表示什么 | 不能用来做什么 |
|---|---|---|
| `data_id` | 一次逻辑数据对象的全局身份 | 不能当内存地址或内容哈希 |
| `stream_id` | 节点输出端口形成的逻辑流 | 不能跨流比较 `sequence_id` |
| `sequence_id` | 某流内严格递增的顺序 | 不能代替唯一身份 |
| `run_id` | 一次 Inspection Pipeline 执行 | 不能代替 Job/批次身份 |
| `job_id` | Job Orchestration 实例或生产任务 | 不能代替单次检测 |
| `artifact_id` | 持久化Artifact语义身份，由版本化`ArtifactIdentityDescriptor`派生 | 不能代替数据发生时间、来源或完整Manifest哈希 |
| `snapshot_id` | Recipe、Project、Calibration 等不可变版本快照 | 不能引用“当前最新版” |
| `buffer_handle` | 有作用域的物理存储访问能力 | 不能持久化到 RunRecord |

即使两个相机帧字节完全相同，它们仍有不同 `data_id`、时间和 lineage；只有当它们的规范Artifact身份描述也相同时，才可以引用同一 `artifact_id`。底层相同载荷块仍可仅按`content_hash`物理去重。因此**逻辑发生身份、Artifact语义身份与物理内容身份必须分开**。

### 3.3 三种引用的职责分工

| 引用 | 本规格只约束的用途 | 字段与编码权威 |
|---|---|---|
| `DataRef` | 逻辑来源、运行内引用和RunRecord关联；不是内存访问能力 | [Data Contract v1.0 §2](./QiVision_Data_Contract_Specification_v1.0.md) |
| `BufferRef` | 临时物理访问、有限作用域、generation与安全回收；不可持久化 | SDK Interface / Plugin ABI |
| `ArtifactRef` | 持久化定位、完整性校验和保留引用 | 本规格定义语义；Recording Format / Platform Protocol定义各自编码 |

这里不再重复声明三种引用的字段集合，避免与权威规格形成两套定义。后续SDK/Protocol草案必须引用上述归属，而不是从本表反向推导ABI结构体。

RunRecord 若要保证以后可以重新打开原始图像，不能只保存 `DataRef`；它还必须通过 Recording Index 定位 `ArtifactRef`。若策略没有保存载荷，记录必须明确 `not-retained`，不能留下一个看似可解析但永远找不到的引用。

#### 3.3.1 三种身份关系导航图

```plantuml
@startuml
' UML 2.0 class diagram
title 3.3.1 三种身份关系导航图
skinparam shadowing false
left to right direction
class "一次数据发生" as OCCUR
class "data_id：逻辑发生身份" as DID
class "buffer_handle：有作用域的物理访问能力" as BH
class "artifact_id：Artifact 语义身份\n由版本化 ArtifactIdentityDescriptor 派生" as AID
class "content_hash：物理内容身份" as CH
class "RunRecord / Catalog" as RR
class "Artifact Store" as STORE

OCCUR --> DID
DID --> BH : 运行期，可能存在
DID --> AID : 按 Recording Policy，可能不存在
DID --> RR
AID --> STORE
AID --> RR
CH --> STORE : 只用于底层载荷块物理去重
BH ..> RR : <<forbidden>> 🔴 不可持久化到 RunRecord
CH ..> AID : <<forbidden>> 🔴 不得当作 Artifact 语义身份
@enduml
```

> **阅读说明**　本图是 §3.2 与 §3.3 两张表的导航摘要，只回答一件事：**逻辑发生身份、Artifact 语义身份与物理内容身份三者必须分开，互不替代**——这正是 §3.2 末段的原话。
>
> `data_id` 是逻辑发生身份；`buffer_handle` 是有作用域的物理访问能力；`artifact_id` 是 **Artifact 语义身份**，由版本化 `ArtifactIdentityDescriptor` 派生；`content_hash` 是 **物理内容身份**，只用于底层相同载荷块的物理去重。两者是不同的身份，本图刻意画成两个节点：**即使两个相机帧字节完全相同，只有当规范 Artifact 身份描述也相同时才可以引用同一 `artifact_id`**，存储实现不得把载荷哈希当作 Artifact 语义身份。
>
> 图中两条「可能存在 / 可能不存在」表示：Buffer 回收后 `DataRef` 仍可存在（§4 末条），而未被 Recording Policy 选中的数据没有 `ArtifactRef`，此时 RunRecord 必须标 `not-retained`（上一段）。**字段集合与编码权威以 §3.3 表格的第三列为准**，本图不定义任何字段。虚线是本规格明令禁止的方向。**身份分离边界DM-2已由[DR-DM-L-001](./decisions/DR-DM-L-001.md)批准；Artifact语义身份边界DM-8已由[DR-DM-S-001](./decisions/DR-DM-S-001.md)批准，但哈希算法和物理编码仍不在批准范围。**

### 3.4 平台数据族

| 数据族 | 代表对象 | 主要版本/生命周期 |
|---|---|---|
| Definition Data | Project、Workflow、Recipe、Device配置 | Schema版本；编辑工作副本，发布不可变Revision |
| Reference Assets | 模型、标定、模板、脚本外资源 | ArtifactRef + 版本/能力Manifest |
| Runtime Occurrence | Image、DepthMap、PointCloud、结果、事件 | data_id；Run内短生命周期，按策略持久化 |
| Execution Facts | RunRecord、NodeExecution、错误、lineage | append/finalize；崩溃可恢复 |
| Recording | 原始/处理中间/结果DataObject的持久化集合 | Recording Manifest/Chunk/Index版本 |
| Observation Data | Preview、日志、指标、诊断 | 可丢/聚合/限时；不能冒充权威结果 |
| Audit Data | 部署、参数修改、人工修正、删除Tombstone | 追加事实，受权限与保留策略约束 |

这些数据族可以共享Artifact基础设施，但不能共享同一种丢失、修改和保留语义。

### 3.5 多输入 `ExecutionInputSet`

多相机或图像+点云节点不能跨流比较 `sequence_id` 后直接配对。Workflow/Synchronization 层为一次节点调用构造运行时信封：

```text
ExecutionInputSet
├── run_id / node_execution_id
├── named_inputs[]: port + role + DataRef
├── selection_policy
├── reference_event_time / clock_domain
├── synchronization_quality / max_skew
└── missing/late input decision
```

- 它记录“本次实际使用了哪些输入”，不是新的大载荷容器；
- 同步选择依赖时钟域、时间质量、触发ID或明确设备同步信息，不能靠不同流的序号相等；
- `wait/drop/fail/use-latest` 等策略属于 Workflow Contract，必须按端口或节点显式声明；
- 选择结果进入 NodeExecution/RunRecord，输出DataObject的直接lineage引用这些实际输入；
- 多输入超时或缺失不得用空DataRef或伪造时间掩盖。

---

## 4. 数据生命周期

内存所有权与持久化是两条正交状态线：DataObject可以在消费者读取的同时进入录制队列，不能用一个互斥状态枚举表达全部情况。

```plantuml
@startuml
' UML 2.0 state machine
title 4. 数据生命周期
skinparam shadowing false
left to right direction
state "Allocated" as A
state "Filling · Producer可写" as F
A --> F
state "Payload Sealed · 载荷只读" as S
state "DataObject Published · 逻辑不可变" as P
F --> S
S --> P
state "AbandonedBeforePublish · 未形成已发布输出" as X
S --> X
X --> R
state "0..N只读Lease/View" as L
P --> L
L --> P
state "Reclaimable · 无合法访问" as R
P --> R
state "Recycled · generation推进" as C
R --> C
@enduml
```

```plantuml
@startuml
' UML 2.0 state machine
title 4. 数据生命周期
skinparam shadowing false
left to right direction
state "Recording Policy" as D <<decision>>
state "not-selected" as N
D --> N
state "pending" as PENDING
D --> PENDING
state "committed · ArtifactRef有效" as OK
PENDING --> OK
state "incomplete · missing_scope已记录" as INCOMPLETE
PENDING --> INCOMPLETE
state "failed · 原因已记录" as FAIL
PENDING --> FAIL
@enduml
```

规则：

- 只有`Allocated/Filling`阶段允许写Payload；`Seal`冻结Payload字节、描述符及读可见性，之后修改载荷必须取得新Buffer；
- `Seal`只完成物理Payload冻结，不等于DataObject已发布。Producer可以在Publish前完成尚不可见的Header、metadata、inline_fields与PayloadRef组装，但不得改写已Seal的载荷或把半成品暴露给消费者；
- `Publish`原子暴露完整DataObject并冻结其Header、metadata、inline_fields、PayloadRef及逻辑载荷值；之后任何逻辑修改都必须创建具有新`data_id`的对象；
- `Publish`之前不得进入其他节点或跨进程发送；
- Seal后因失败、取消、Deadline或显式放弃而未能Publish时，必须进入`AbandonedBeforePublish`：该候选载荷不构成已发布DataObject，不得形成可被消费者、DataPublication或RunRecord当作成功输出使用的DataRef，也不得被后续attempt沿用为同一个已Seal逻辑载荷；Producer必须释放`SealedBufferOwner`，并按原属Pool和对应`node_execution_id`记录放弃原因、对象数与字节数。只有全部合法Lease/Pin/Mapping结束后，物理Buffer才可进入Reclaimable，并以推进后的generation供后续独立分配使用；
- 不可变性约束消费者可观察行为，不禁止未来的copy-on-write或独占move优化；只有引擎证明旧对象无其他Lease、Preview/Recording观察和持久化需求时，才可转移/复用物理存储，输出仍必须获得新`data_id`；
- generation 用于拒绝已释放后的陈旧引用，**不得在仍有合法且存活的读者时强制复用内存**；跨进程读者的“存活”与安全回收按§6.2.1判定；
- Recording完整性的唯一规范状态为`not-selected | pending | committed | incomplete | failed`，其权威语义见§11.2；`queued`、`writing`等实现进度只能作为独立诊断阶段，不能进入或替代Recording完整性状态；
- 持久化失败不会让不存在的 Artifact 看起来成功；RunRecord 必须记录失败和完整性状态；
- `data_id` 生命周期独立于 Buffer：Buffer 回收后，DataRef 仍可存在，但只有存在 ArtifactRef 时才能恢复载荷。

---

## 5. 热路径：不要建设全局 `DataManager`

### 5.1 推荐拓扑

```plantuml
@startuml
' UML 2.0 component diagram
title 5.1 推荐拓扑
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "Node Producer" as P
component "Bounded Workflow Edge" as E
P --> E : DataObject/Buffer Lease
component "Node Consumer A" as C1
E --> C1
component "Node Consumer B" as C2
E --> C2
component "Preview Service" as PR
E ..> PR : DataPublicationPort · best-effort
component "Recording Service" as RR
E ..> RR : DataPublicationPort · recording policy
component "Preview Pool" as PP
PR --> PP
component "Recording Staging Pool" as RP
RR --> RP
component "Artifact Store" as AS
RP --> AS
@enduml
```

工作流热路径传递受控引用，不通过：

- SQL 查询；
- 全局以 `data_id` 查找大载荷的注册表；
- 临时 BMP/PNG/PLY 文件；
- WPF 托管对象集合；
- 无界消息队列；
- 持有平台全部数据对象的单例缓存。

### 5.2 为什么不能用全局 Data Manager

全局 Data Manager 看似统一，实际会把以下语义混在一个锁和一个生命周期里：

- 工作流的确定性交付；
- Preview 的允许丢帧；
- Recording 的持久化完整性；
- Catalog 的查询一致性；
- Project Artifact 的版本和去重；
- 内存与磁盘保留策略。

结果通常是全局锁、隐式引用、无法定位的内存增长和任一慢消费者拖住所有生产者。QiVision 只统一标识、契约和可观测性，不统一成一个万能对象。

### 5.3 `DataPublicationPort`

Preview/Recording不能轮询Buffer Pool，也不能让Workflow Engine依赖具体服务。DM-16已由[DR-DM-L-001](./decisions/DR-DM-L-001.md)批准窄观察端口的存在与责任边界；其Gate A机器定义已由[DR-WORKFLOW-GATEA-001](./decisions/DR-WORKFLOW-GATEA-001.md)限范围批准：

```text
DataPublication
├── run_id / node_execution_id
├── output_port_id
├── DataRef
├── delivery_profile
└── scoped lease factory / acquisition capability
```

- Workflow只发布事实和受控获取能力，不知道WPF、Viewer、数据库或文件格式；
- Preview订阅使用非阻塞best-effort profile，提交失败立即统计并返回；
- Recording订阅使用明确的required/best-effort profile；提交端先返回accepted/rejected，required被拒绝或最终提交失败属于Workflow/Job正式语义；
- Workflow调度线程上的发布动作必须有界、非阻塞，只能向有界观察分发器提交事实/Capability或立即返回拒绝；不得在该线程内联调用订阅者任意工作，也不得执行复制、LOD、压缩、IPC或磁盘I/O；
- DataPublication本身不延长载荷生命周期，只有成功取得的Lease或复制到独立Pool后才拥有访问权。

`delivery_profile`字段在DM-L中只批准“必须显式引用交付类别”；其取值域和accepted/rejected语义现由[DR-DM-E-001](./decisions/DR-DM-E-001.md)批准的DM-6冻结，`FD-DM16-DM6`已按相同七类Registry关闭。后续若改变Profile分类，必须重新评审DM-16与Workflow Contract端口形状。

Preview Service完成字段裁剪/LOD后只依赖公开 `PreviewSink`：本机共享内存、Platform Protocol低频预览和Viewer3D.Transport分别作为适配器注入。Preview Service不得通过条件分支直接依赖某个Viewer或传输实现。

---

## 6. Buffer 所有权与资源池隔离

### 6.1 核心资源池与跨进程隔离池

| 资源池 | 用途 | 满时行为 |
|---|---|---|
| Production Pool | 相机采集、算法输入输出、工作流热路径 | 按 Workflow Edge 的显式交付策略处理，不能被 Preview 占用 |
| Preview Pool | LOD、缩略图、字段裁剪、压缩前数据 | 丢弃旧预览或当前预览；不得等待 Production Pool |
| Recording Staging Pool | 等待编码/分块/落盘的数据 | 按 Recording Policy 明确阻塞、失败或降级；不得静默处理 |
| Plugin/Export Session Pool | 隔离Plugin Host或其他跨进程消费者的副本/会话专属映射 | 按插件调用Deadline拒绝/失败或熔断；不得借用Production Pool掩盖容量不足 |

前三类是每条检测链都必须考虑的核心池；Plugin/Export Session Pool只在跨进程消费者存在时启用。它们可使用同一底层分配器，但预算、队列、指标和所有权必须逻辑隔离，不能让Preview或隔离插件侵蚀已登记的Production保留能力。

逻辑隔离不是一句账面声明。共享Allocator必须证明碎片、缓存、隐藏reserve和quarantine重分类不会绕过Production保留预算，并把无法分配与隔离造成的物理容量损失归因到原属Pool；证明不足时必须采用物理分区、Production预分配或独立Export区域。具体容量守恒字段与Allocator实现由R-BUFFER/SDK规格冻结，本条只冻结举证责任和安全退路。

#### 6.1.1 资源池隔离导航图

```plantuml
@startuml
' UML 2.0 component diagram
title 6.1.1 资源池隔离导航图
skinparam shadowing false
skinparam componentStyle uml2
component "同一底层分配器（允许）" as ALLOC
component "Production Pool：采集 · 算法 · 热路径" as PROD
component "Preview Pool：LOD · 缩略图 · 压缩前" as PREV
component "Recording Staging Pool：编码 · 分块 · 落盘前" as REC
component "Plugin / Export Session Pool：跨进程副本与会话映射" as PLUGEXP

ALLOC --> PROD
ALLOC --> PREV
ALLOC --> REC
ALLOC --> PLUGEXP

PREV ..> PROD : <<forbidden>> 🔴 不得借用
REC ..> PROD : <<forbidden>> 🔴 不得借用
PLUGEXP ..> PROD : <<forbidden>> 🔴 不得借用
@enduml
```

> **阅读说明**　本图是上表的导航摘要，只表达一条主干：**四类池可以共用底层分配器，但预算、队列、指标与所有权必须逻辑隔离**，Preview / Recording / 隔离插件都不得借用生产池。
>
> **各池的「满时行为」以上表为准**——它们互不相同（Production 交由 Workflow Edge 的交付策略、Preview 丢弃、Recording 按 Policy 明确失败或降级、Plugin/Export 按 Deadline 失败或熔断），本图刻意不重复。前三类是每条检测链的核心池，Plugin/Export 仅在跨进程消费者存在时启用。

### 6.2 Preview 获取机制

默认流程：

1. `try_acquire` 生产数据的短期只读租约；失败即丢弃该预览；
2. `try_reserve` Preview Pool；失败即释放生产租约并丢弃；
3. 在明确的字节/时间预算内复制或生成 LOD；
4. 立即释放生产租约；
5. 后续压缩、IPC、GPU 上传只使用 Preview Pool；
6. Viewer 落后时使用容量有界的 latest-wins 队列。

未来允许 GPU 共享资源或受控 pin，但必须满足：

- 生产者从不等待 Viewer 确认；
- pin 有独立帧数、字节数和时长预算；
- 超预算拒绝新 Preview，而不是撤销仍在读取的合法内存；
- generation 检测陈旧访问，不替代安全的所有权协议。

#### 6.2.1 跨进程租约的存活性与回收

跨进程Lease不能依赖RAII，也不能仅凭“心跳超时”复用同一片内存。心跳超时只能证明持有者**可疑**，不能证明其CPU已停止读取；若此时推进generation并复用内存，仍可能产生跨进程use-after-free。

默认边界：

- Viewer/Transport只读取Preview Pool或会话专属导出区，**不得跨进程持有Production Pool Lease**；
- 普通隔离Plugin Host默认从受控Export/Plugin Staging Pool获取副本或会话专属共享映射；该预算与Production Pool隔离；
- 进程内消费者依赖RAII、取消与线程监督。线程挂死时不能假装Lease已释放，必须进入模块故障/宿主重启策略。

确需跨进程零拷贝时，Lease记录至少包含：

```text
CrossProcessLease
├── lease_id / buffer_handle / generation / runtime_epoch
├── holder_process_identity / holder_session_id
├── issued_at / deadline
├── heartbeat / liveness_epoch
├── mapped_region_id / access capability
└── state: active | suspect | revoking | reclaimed | quarantined
```

安全规则：

1. 超时、心跳丢失或进程无响应先将Lease标为`suspect`，停止续租和新能力发放；
2. 只有在**确认持有进程已退出或被终止，且共享映射已由OS/宿主关闭**后，才能把同一物理区域标记为reclaimed、推进generation并复用；
3. 不能确认死亡/解绑时，旧区域进入`quarantined`，不得称为reclaimed或复用；若它是可整体废弃的会话专属区域，可以创建不同`region/epoch`恢复服务，但旧区域仍保持隔离，直到取得安全回收证明；系统按有界预算触发宿主终止、插件熔断或本次Run/Job明确失败；
4. 强制失效属于故障恢复事件，必须记录holder、原因、时间、被隔离字节数和后续处置，不能计为正常回收；
5. “活跃读者”指持有者仍存活、Lease在有效期内且会话未撤销；死亡或已安全终止的持有者不再是活跃读者，但**超期本身不等于死亡**。

`holder_process_identity`不得只使用可复用PID；必须包含进程创建身份或不可伪造的会话nonce。Deadline与heartbeat年龄使用Host本地单调Clock判断，远端墙钟或远端单调钟只作诊断，不能直接成为安全回收证明。

这一规则允许系统从死亡消费者恢复容量，同时不以存活性检测替代内存安全证明。

#### 6.2.2 跨进程 Lease 安全回收判定导航图

```plantuml
@startuml
' UML 2.0 activity diagram
title 6.2.2 跨进程 Lease 安全回收判定导航图
skinparam shadowing false
start
:检测到超时 / 心跳丢失 / 进程无响应;
:标记 suspect\n停止续租与新能力发放;
if (已确认持有进程退出或被终止，\n且共享映射已由 OS / 宿主关闭？) then (是)
  :reclaim 同一物理区域\n推进 generation 后复用;
else (否)
  if (该内存是可整体废弃的\n会话专属区域？) then (是)
    :创建不同 region / epoch 恢复服务;
    :旧区域保持 quarantined\n不得称为 reclaimed 或复用;
  else (否)
    :标记 quarantined，不得复用;
    :按有界预算触发宿主终止 / 插件熔断 /\n本次 Run 或 Job 明确失败;
  endif
endif
:记录故障恢复事件\nholder · 原因 · 时间 · 隔离字节数 · 后续处置;
note right
  不得计为正常回收。
end note
stop
@enduml
```

> **⚠️ 本图不是状态机。** 上方 §6.2.1 只定义了 `active | suspect | revoking | reclaimed | quarantined` **五个状态取值，并未定义状态迁移集合**。因此本图画的是**安全回收的判定条件**，不是状态迁移；图中除 `suspect`、`quarantined` 两个规则 1、3 直接命名的状态外，不把任何两个状态名用箭头连起来。**不得据此图实现状态机**；若要把迁移集合固定下来，必须作为独立决策登记。
>
> **阅读说明**　本图只表达一条主干：**超时只能证明持有者「可疑」，不能证明其 CPU 已停止读取；复用同一物理区域必须另外取得死亡与映射关闭证明。** 可整体废弃的会话区域只允许换用不同`region/epoch`恢复服务，不能把旧区域改名为reclaimed后复用；不具备任一安全恢复路径时按规则3保持隔离。
>
> **规范性判定以上方五条规则为准**：规则3定义`quarantined`的处置；规则4要求强制失效必须作为故障恢复事件记录，不得计为正常回收；规则5定义「活跃读者」并明确**超期不等于死亡**。图中不表达预算数值、超时时长或宿主处置实现——本规格未定义这些。**DM-4已由[DR-DM-L-001](./decisions/DR-DM-L-001.md)批准；状态编码、超时数值与共享内存协议仍未冻结。**

### 6.3 复制不是天然失败

首版允许一次有界 CPU 复制和一次 GPU 上传。正确目标是：

- 复制次数和字节量可观测；
- 生产路径不发生意外复制；
- 大数据不进入托管堆；
- 慢消费者不能钉住生产 Buffer；
- 未来可以替换为共享内存或 GPU 共享资源，而不改变逻辑契约。

未经测量不得宣称“零拷贝”。

### 6.4 Recording 获取机制

- Best-effort Recording 使用非阻塞 `try_reserve` 独立 Staging Pool；池满则释放生产租约并记录缺失，不得等待生产者；
- Required Recording 在发布时必须取得有界Staging容量，否则按已批准Policy拒绝/失败；若要求“落盘后Run才完成”，由Run Finalization Barrier等待Artifact提交，不在节点调度线程持有Production Buffer等待磁盘；
- 编码、压缩和磁盘I/O只使用Recording Staging资源，不长期持有Production Buffer；
- 若未来使用共享页或pin减少复制，仍需独立字节/帧/时长预算，并区分Required与Best-effort；
- Recording未启用时不得因为预留Staging预算降低Production Pool可用容量。

---

## 7. 每条数据边必须声明交付策略

不同数据不能共用一个默认背压语义：

| Profile | 数据 | 典型策略 | 丢失处理 |
|---|---|---|---|
| Inspection | 工作流节点输入输出 | bounded + lossless；容量和等待由 Workflow Contract 定义 | 不允许静默丢失；超时/资源耗尽使本次 Run 明确失败 |
| Preview | Studio/Operator 观察数据 | bounded + latest-wins | 允许丢失，必须统计，不影响生产结果 |
| Actuation Result | PLC/机器人/剔除机构所需OK/NG、坐标与控制结果 | 内存内有界、带Deadline的可靠交付；不得等待磁盘I/O | 不可静默丢失；超时或资源耗尽使Run/Job按已批准策略明确失败或停机 |
| Result Notification | SDK、Operator、MES/SCADA结果与报警通知 | 有界可靠投递；可并行使用Durable Outbox重试 | 不得阻塞Actuation关键路径；失败进入诊断、重试与积压策略 |
| Recording Required | 合规或复现必需数据 | 持久化成功是 Run 完成条件之一 | 失败使 Run/Job 明确失败或进入预先批准的停机策略 |
| Recording Best Effort | 调试、抽样、容量受限数据 | 有界 staging + 可降级 | 允许不保存载荷，但 RunRecord 标记 incomplete/not-retained |
| Telemetry | 高频指标 | 聚合/采样 | 允许采样，保留计数与时间窗 |

节点端口不能只写“队列长度 N”，还要声明满时行为、超时、取消、是否允许丢弃，以及丢弃如何进入 RunRecord/Metric。

`delivery_profile`不是自由字符串。Gate A冻结上述七类稳定语义名称及其版本化Registry；实现可以在独立命名空间增加扩展Profile，但不得用扩展名改变七类标准Profile的丢失、背压或关键路径语义。每次Run必须绑定实际使用的Registry版本，未知必需Profile必须拒绝，不能回退到Inspection或Preview默认值。

观察/持久化消费者的提交与最终完成是两个不同事实：

```text
PublicationAdmission
├── publication_id / subscriber_id
├── delivery_profile_id + version
├── outcome: accepted | rejected
└── rejection_reason? / reservation_reference?

PublicationCompletion（仅accepted后存在）
├── publication_id
├── outcome: committed | incomplete | failed | cancelled
└── diagnostic / missing_scope?
```

- `accepted`只表示消费者已在该Profile的有界预算内取得处理责任或必要预留，不表示Artifact已经持久化、外部副作用已经生效或通知已经送达；
- `rejected`必须在有界提交调用内返回，Required Recording的拒绝立即成为正式Run/Job失败事实，Preview拒绝只计数并释放能力；
- 一个`accepted`提交必须最终产生Completion或在恢复后明确成为`incomplete/failed`，不得永久停留为无归因的“处理中”；
- Inspection边的节点消费由Workflow Edge自身确认，不得借用Preview的可丢弃Admission语义；Actuation Result也不得借用Durable Outbox的磁盘确认冒充现场投递。

Actuation投递与结果持久化是两条并行路径。RunRecord/Recording负责留下权威事实，PLC关键路径不得先等待文件、数据库或Outbox落盘。若特定合规产品要求“先持久化再放行”，必须作为显式、经批准且带Deadline/失败动作的`ActuationPolicy`，通过Run Finalization Barrier或等价协调实现；它不是数据边的默认选项，也不得由存储实现自行开启。

外部副作用必须有独立事实模型，不能只靠`run_state=failed`反推：

```text
ExternalEffectRecord
├── effect_id / run_id / node_execution_id
├── sink_id / target_id
├── idempotency_key? / payload_digest
├── dispatch_time / deadline
├── delivery_state
│   └── not_attempted | dispatching | acknowledged | applied_confirmed | failed | unknown
├── acknowledgement_semantics
│   └── none | transport | command_accepted | physical_effect
├── evidence_level
│   └── volatile | durable_intent | target_queryable
└── error / diagnostic reference?
```

- `acknowledged`只能表示所声明层级的确认；TCP写成功、PLC收到命令和物理工件已剔除不是同一事实；
- 发送后响应丢失、Runtime在发送窗口崩溃或目标不可查询时，状态必须为`unknown`，不得猜成成功或失败；
- 目标支持时使用`effect_id/idempotency_key`查询或抑制重复；平台不对不支持幂等/回查的外部设备承诺“恰好一次”；
- 低延迟策略允许先走内存路径、异步持久化，此时RunRecord必须声明`effect_journal_completeness`，崩溃恢复可能只能给出`possibly-missing/unknown`；要求崩溃后仍可证明副作用的产品必须显式选择`durable_intent`或“Required Evidence先提交再Actuation”的策略，并接受相应延迟；
- 当副作用处于`dispatching/acknowledged/applied_confirmed/unknown`之一且Required Recording最终失败时，Runtime必须产生独立的`RequiredEvidenceGapAfterActuation`事件，携带Run、effect、Recording Policy和缺失范围。Project/Job Policy必须预先映射为停线、隔离批次、人工确认或其他明确动作；不得只留下普通Run失败。

`ExternalEffectRecord`必须遵守下列单调事实规则：

- 在跨越可能产生副作用的发送边界之前，Runtime必须先建立`effect_id`并把状态推进到`dispatching`；无法建立该事实时不得发送；
- 只有能够证明命令尚未跨越副作用边界的错误才可以从`dispatching`进入`failed`；发送结果不确定时必须进入`unknown`；
- `acknowledged`与`applied_confirmed`只能由声明的确认能力和证据推进，不得因等待超时倒退为`failed`；
- `unknown`之后可以通过目标查询、对账或人工确认追加`applied_confirmed`或`failed`的调和事实，但不得删除原`unknown`历史；
- 同一个`effect_id`的重复事件必须幂等；任何自动重试都必须产生可追踪attempt并满足目标声明的去重/回查能力。

### 7.1 Actuation 与 Required Recording 交叉失败导航图

```plantuml
@startuml
' UML 2.0 sequence diagram
title 7.1 Actuation 与 Required Recording 交叉失败导航图
hide footbox
skinparam shadowing false
autonumber
participant "Workflow（Runtime 侧）" as WF
participant "ExternalEffectRecord（Runtime 拥有）" as EFF
participant "Actuation Sink（PLC 等外部目标）" as ACT
participant "Recording Service" as REC
participant "RunRecord / 事件面" as RUN

note over EFF: 初始 delivery_state = not_attempted
par 外部副作用路径 · 内存内有界 · 不等磁盘
WF->>EFF: 在投递边界先置 dispatching
WF->>ACT: 投递 OK/NG
ACT-->>WF: 确认，并声明 acknowledgement_semantics
WF->>EFF: 按所声明层级置 acknowledged 或 applied_confirmed
note over EFF: 确认丢失或 Runtime 在发送窗口崩溃时置 unknown\n不得猜成成功或失败
else Required Recording 路径 · 不阻塞投递
WF->>REC: 提交 Required Recording
REC-->>RUN: committed，或最终失败
end
alt delivery_state 属于 dispatching / acknowledged / applied_confirmed / unknown 且 Required Recording 最终失败
RUN->>RUN: 产生 RequiredEvidenceGapAfterActuation
note over RUN: 携带 Run、effect、Recording Policy、缺失范围\n按 Project/Job Policy 预先映射的处置执行
end
@enduml
```

> **阅读说明**　本图是本节末尾若干条规则与 §10 RunRecord 模型的导航摘要，只表达一条主干：**Actuation 投递与结果持久化是两条并行路径**，二者交叉失败时必须产生独立事件，而不是退化成普通 `run_state=failed`。
>
> **`par` 的两条泳道是真正并行的，不是先后关系**：Required Recording **不等待** PLC 确认，Actuation 投递也**不等待** Recording 落盘。图中不表达两条路径的相对完成顺序——本规格只要求投递不进入磁盘等待，未规定谁先完成。
>
> 三处顺序与归属是刻意画出来的，都能在上方条款找到依据：`ExternalEffectRecord` 由 Runtime 拥有，**状态在投递边界先落到 `dispatching` 再发出外部命令**，否则存在「副作用已逸出而其状态尚不存在」的崩溃窗口；外部目标的确认**经 Runtime 回写**，不直接改写记录；`alt` 条件严格等于上方条款列举的四个状态，不含 `not_attempted` 与 `failed`。上方 `delivery_state` 的完整取值为 `not_attempted | dispatching | acknowledged | applied_confirmed | failed | unknown`，`acknowledgement_semantics` 的取值为 `none | transport | command_accepted | physical_effect`；**`acknowledged` 只能表示所声明层级的确认**，TCP 写成功、PLC 收到命令与物理工件已剔除不是同一事实。
>
> **规范性结论以本节正文为准**：投递不得等待磁盘 I/O；「先持久化再放行」只能作为显式、经批准且带 Deadline/失败动作的 `ActuationPolicy`，不是数据边的默认选项；`RequiredEvidenceGapAfterActuation` 是可查询、可订阅、可审计的正式事件（§10）。图中不表达超时数值、重试次数、幂等查询手段或具体 PLC 协议——本规格未定义这些。**相关决策DM-6、DM-10已由[DR-DM-E-001](./decisions/DR-DM-E-001.md)批准。**

---

## 8. 数据存储分层

| 层 | 保存什么 | 生命周期 | 权威性 |
|---|---|---|---|
| Live Data | 当前 Run 的 DataObject 与 Buffer | µs ～ 秒/分钟 | 当前执行权威 |
| Ephemeral Cache | Preview、缩略图、解码缓存、最近结果 | 可随时重建 | 非权威 |
| Artifact Store | 图像、点云、模型、标定、录制分块、诊断包 | 策略控制 | 持久化载荷权威 |
| Metadata Store | Project/Recipe版本、RunRecord、Audit、Catalog索引 | 长期 | 元数据权威 |
| Export/Archive | 经签名或校验的部署包、录制包、客户导出 | 显式管理 | 交换/归档权威 |

禁止：

- 在 Metadata Store 中默认存大 BLOB；
- 把 Ephemeral Cache 当唯一原始数据；
- 让外部绝对文件路径成为 Project 或 RunRecord 的长期身份；
- 通过扫描工作目录猜测哪些文件属于哪个 Run。

---

## 9. Artifact Store

### 9.1 不可变、内容寻址

推荐 Artifact：

```text
ArtifactManifest
├── artifact_id
├── manifest_hash          完整规范Manifest摘要
├── content_hash           编码后存储载荷/分块的算法 + 摘要
├── logical_content_hash?  仅当该逻辑类型已有规范化编码时可选
├── logical_type / media_type
├── logical_size / stored_size
├── encoding / compression
├── contract_version
├── created_time
├── chunks[]               可选
└── integrity metadata
```

- Artifact 提交后不可原地覆盖；
- `artifact_id = hash(ArtifactIdentityDescriptor v1)`；身份描述只包含`identity_namespace/version`、`logical_type/media_type`、契约版本、规范编码参数、逻辑大小，以及按角色/名称排序的**完整载荷**内容摘要；
- `manifest_hash`对完整规范Manifest计算，但必须排除`manifest_hash`字段本身及另行附加的签名封装，避免自引用；
- `created_time`、存储URI、节点位置、replica、访问时间、Catalog字段，以及物理chunk边界/offset/压缩分块布局**不得**进入`artifact_id`派生；这些字段可进入完整`manifest_hash`；
- 相同`ArtifactIdentityDescriptor`必须产生相同`artifact_id`；同字节但逻辑类型或规范编码解释不同可以产生不同`artifact_id`；物理分块方式变化不得改变Artifact身份；
- `content_hash` 默认校验实际存储字节；只有类型规格定义了唯一规范化编码时才能声明`logical_content_hash`，禁止不同实现各自规范化后声称可逻辑去重；
- 相同载荷块可按content hash物理去重，但不同DataObject occurrence仍分别记录；
- Project、模型、标定与录制数据可以使用同一内容寻址基础设施，但命名空间、权限和保留策略分开；
- 具体哈希算法、目录布局和对象存储产品属于实现选择，Manifest 必须记录算法；
- 外部文件导入先复制/校验进入受管 Artifact Store，项目不长期依赖用户桌面的绝对路径。

### 9.2 Artifact 提交

```text
write temporary chunk
  → close + checksum
  → commit chunk
  → write manifest/index temporary
  → atomic publish manifest
  → update Catalog asynchronously
```

只有 Manifest 原子发布后 ArtifactRef 才有效。崩溃留下的临时块由恢复任务识别，不得被查询结果当成完整 Artifact。

---

## 10. RunRecord 模型

RunRecord 是一次 Run 的可追溯事实，不是图像数据库：

```text
RunRecord
├── run_id / job_id / trigger_id
├── project_revision / recipe_snapshot_id
├── deployment_id / runtime_build
├── plugin + algorithm + model versions
├── start/end/terminal state
├── node executions[]
│   ├── node_instance_id / version
│   ├── start/end/duration/state/error
│   ├── ExecutionInputSet / input DataRefs / synchronization quality
│   └── output DataRefs
├── result summaries / OK-NG
├── external effects[]: ExternalEffectRecord
├── effect_journal_completeness
├── artifact index[]
│   ├── data_id
│   ├── retention_status
│   └── ArtifactRef? / failure reason
├── direct lineage index
├── recording completeness
└── diagnostics references
```

规则：

- Run开始必须先建立`Started`事实，再把该Run对调度器或外部客户端报告为`Running`；Gate A至少保证Runtime进程崩溃后可恢复该事实，断电级保证由部署Capability另行声明，不得把未验证的断电耐久性写成默认承诺；
- 执行期间事实以带稳定`event_id`和Run内单调序号的append/finalize模型记录；重复追加必须幂等，序号缺口必须可检测，不能以覆盖当前行代替事件历史；
- 每个Run只能有一个权威终态摘要；并发出现完成、取消、超时或崩溃恢复时按Workflow Contract批准的状态竞争表裁决，失败分支不得各写一份“最终状态”；
- 崩溃后没有终态的记录必须收敛为Run终态`failed`，并以独立的恢复完整性事实标记`incomplete`及其缺失范围，不能引入未登记的`aborted` Run状态，也不能让记录消失；
- 修正或人工标注不覆盖原记录，使用带操作者、原因和时间的 Amendment/Audit；
- RunRecord 存摘要和引用，不嵌入完整图像/点云；
- Artifact 未保存时仍保留 DataRef、摘要、策略和 `not-retained` 原因；
- 同一 Run 的 Recipe 必须引用启动时快照，不引用可变“当前配方”。
- 外部副作用按独立状态记录；Run终态、Recording完整性和Actuation状态不得折叠成一个枚举；
- `RequiredEvidenceGapAfterActuation`属于可查询、可订阅和可审计的正式事件，不能只写日志。
- `effect_journal_completeness`必须区分`complete`、`incomplete`与`possibly_missing`；它描述副作用事实日志的证据完整性，不得被Run终态或Recording完整性替代。

---

## 11. Recording 模型

### 11.1 Recording Policy

策略至少能按以下条件组合：

```text
scope: project / workflow / node port / data type
when: always | on-ng | on-error | sampled | manual | never
mode: required | best-effort
content: raw | processed | result | preview
sampling: every-N / time-window / probability
retention_class
compression_profile
```

`raw`、`processed` 和 `preview` 必须分开。Preview Artifact 不得被 Replay 冒充为原始输入。

### 11.2 录制包

正式 Recording Format 以后单独冻结，但架构至少要求：

```text
Recording
├── manifest
│   ├── recording_id
│   ├── Data Contract / Recording Format version
│   ├── project + recipe + calibration revisions
│   ├── plugin/model/runtime versions
│   └── completeness / close state
├── append-only chunks
├── data_id → chunk/range index
├── stream/time/sequence index
├── checksums
└── optional signatures
```

- 分块避免单个超大文件和全量重写；
- 每块独立校验，Manifest 最后封口；
- 崩溃后允许恢复到最后完整块，并明确标记不完整尾部；
- Required Recording 失败时必须按产品策略停止/失败，不能一边声称合规一边继续；
- Best-effort Recording 可丢载荷，但必须留下缺失范围和原因。

Recording完整性必须按Policy要求的每个逻辑项计算，而不是只看录制文件是否存在。最小状态为`not-selected | pending | committed | incomplete | failed`；`committed`要求全部Required项已有有效ArtifactRef和已发布Manifest，Best-effort缺失必须进入`incomplete`及`missing_scope`，不得仍标完整。

Required Recording的`accepted`必须对应可追踪的有界Staging预留或等价容量承诺；不能先返回accepted，再因为从未预留资源而把正常竞争描述成偶发磁盘故障。最终Artifact提交仍可失败，失败进入Run Finalization Barrier和已批准Policy。该Barrier只等待Recording完成，不得让节点调度线程持有Production Lease或让默认Actuation路径等待磁盘。

### 11.3 `on-ng` / `on-error` 的延迟判定

NG或错误通常在原始输入产生之后才知道。策略不能等Run结束再回头读取已经复用的Production Buffer。实现必须选择并显式预算：

1. 将候选数据先复制到按Run隔离的有界Pending Recording Staging，终态后提交或丢弃；或
2. 先提交短期Artifact，终态后提升Retention Class或让其按短TTL清理；
3. 连续流需要前触发数据时，使用独立、明确容量的Recording Ring，不复用Production Pool充当历史缓存。

Pending预算不足时，Required策略必须拒绝启动/明确失败，Best-effort策略记录该Run未能保留候选载荷。禁止用陈旧Buffer Handle在终态后“尝试补录”。

---

## 12. Project、Recipe、模型与标定资源

| 对象 | 建模方式 |
|---|---|
| Project | 带 Schema 版本的不可变 Revision；Studio 编辑的是工作副本 |
| Recipe | 参数值集合；Run 启动时解析并冻结为 Recipe Snapshot |
| Model | ArtifactRef + 模型格式/推理后端/兼容能力 Manifest |
| Calibration | 不可变 revision + frame 关系 + ArtifactRef；DataHeader引用 revision |
| Deployment Package | 已解析依赖、平台约束、资源哈希与签名的发布快照 |

同名资源不是身份。更新模型、标定或配方产生新 Revision；旧 Run 永远指向旧 Revision。垃圾回收前必须证明没有 Project Revision、Deployment、RunRecord 或 Recording Manifest 仍引用 Artifact。

---

## 13. Catalog 与查询

Data Catalog 是元数据索引，不是热路径对象仓库，也不是 Artifact 的唯一真相。

首批查询维度：

- 时间范围、Runtime/设备、Project/Recipe revision；
- run_id、job_id、批次/产品序列号；
- OK/NG、错误类别、节点和算法版本；
- data type、stream_id、是否录制、完整性；
- model/calibration/deployment revision；
- operator amendment 和审计事件。

规则：

- Catalog 更新可异步，但必须能从 RunRecord/Manifest 重建；
- Catalog 命中不代表 Artifact 一定可读，读取时仍校验 Manifest、权限和 checksum；
- 查询 API 返回分页摘要和受控下载句柄，不直接返回任意服务器文件路径；
- 不允许插件直接读写 Catalog 私有数据库表。
- Catalog条目必须携带其来源Manifest/RunRecord的身份或Revision，使重建、重复投影和陈旧条目清理可以幂等；索引延迟、缺失或陈旧不得改变源事实。

---

## 14. 保留、容量与删除

### 14.1 Retention Class

保留策略是显式对象，不散落在各节点布尔参数中：

```text
RetentionClass
├── max_age
├── max_total_bytes
├── minimum_free_space / watermarks
├── priority
├── legal_hold? / protected?
├── delete_mode
└── applies_to
```

建议至少区分：Project/Deployment、Required Recording、NG/Error、Sampled Raw、Preview Cache、Diagnostics。

### 14.2 水位与退化

下表中的“后台清理”与“加速清理”只在OD-1已经批准、实现通过相应Conformance且明确启用生产删除策略后才允许执行物理删除。在OD-1关闭前，Normal与High Watermark只能计算删除候选、执行dry-run、报告预计可回收容量并发出告警；不得因水位状态自行删除生产Artifact。

| 状态 | 行为 |
|---|---|
| Normal | 按策略录制；OD-1关闭前仅评估清理候选，关闭后才可按已批准策略后台清理 |
| High Watermark | 发出预警并加速评估低优先级和已过期Artifact；OD-1关闭后才可执行已批准的物理清理 |
| Critical Watermark | 停止 Best-effort 原始数据录制或降低采样，并记录降级 |
| Required Data 无空间 | 拒绝启动或使 Job 明确失败，不静默继续 |

### 14.3 删除安全

- 删除先产生带原因和审计的 Tombstone；
- 内容去重后，不能只靠一次无事务保障的数据库 `ref_count--` 就立即删物理块；删除前必须由可审计、可重建的引用事实证明不可达；
- Project、Deployment、Recording、RunRecord 保留要求可能不同，物理 Artifact 只有在所有有效引用均不可达时才能清理；
- 删除 Catalog 索引不等于删除 Artifact；删除 Artifact 也不等于可以删除审计事实；
- 当前版本不承诺云归档和跨站点复制，但接口不得假设 Artifact 一定位于本地磁盘。
- Tombstone只记录删除意图、范围、依据与审计事实，本身不证明Artifact已经不可达，也不授权立即物理删除；执行物理删除前仍须由OD-1未来批准的算法在一致快照上证明不可达；
- 在OD-1关闭前，Gate A只允许对隔离测试数据执行dry-run和显式测试清理，不得对生产Artifact启用后台自动物理删除。

### 14.4 开放设计 OD-1：引用图清理算法

本规格冻结“不可达才可物理删除”的安全不变量，**尚未假装选定具体垃圾回收算法**：

| 候选 | 优点 | 主要风险 |
|---|---|---|
| 事务引用计数 | 增量成本低、回收及时 | 跨存储事务、漏记/重复记账、循环与灾难恢复复杂 |
| 全量标记-清扫 | 以权威引用源重建，易审计 | 百万级RunRecord扫描成本、I/O峰值和完成时间不可接受 |
| 增量/分代追踪 | 可限制单轮预算，适合连续生产 | 游标、写屏障、快照一致性和恢复设计更复杂 |
| 混合方案 | 引用计数做候选，增量追踪/周期审计兜底 | 两套机制的一致性与运维复杂度 |

`OD-1`必须在首个生产级Retention/自动删除实现开始前，以ADR/RFC选择算法并给出：权威根集合、并发更新一致性、单轮I/O/CPU预算、崩溃恢复、Legal Hold、误删防护和容量耗尽演练。Gate A只验证Tombstone、引用事实可重建和清理dry-run/隔离测试数据；不得基于未完整实现的引用图对生产Artifact执行后台物理删除。

---

## 15. 崩溃一致性与恢复

必须覆盖：

| 故障点 | 恢复结果 |
|---|---|
| Run 已开始、Runtime 崩溃 | Run终态恢复为`failed`，另记恢复完整性`incomplete`及缺失范围；不得引入未登记的`aborted` Run状态 |
| Artifact 块写到一半 | 不发布 Manifest；临时块可清理 |
| Artifact 已提交、Catalog 未更新 | 后台从 Manifest/RunRecord 重建索引 |
| RunRecord 已引用 Artifact、文件损坏 | 读取失败并报告 checksum/integrity 错误，不返回部分数据冒充成功 |
| 磁盘满 | Required/Best-effort 按各自策略明确失败或降级 |
| 断电发生在录制尾部 | 保留最后完整块，Manifest 标记 incomplete |
| Actuation已发出、确认返回前Runtime崩溃 | ExternalEffect/Run恢复为`unknown`或`possibly-missing`；若目标支持，以idempotency key查询/对账；不得盲目重发 |
| Actuation可能已生效、Required Recording随后失败 | 产生`RequiredEvidenceGapAfterActuation`，保留副作用状态与缺失证据范围，执行预先批准的停线/隔离/人工处置策略 |

数据库事务不能覆盖文件系统/对象存储的全部原子性。实现应采用可恢复状态机和幂等提交，不假设“写数据库 + 写文件”天然是一个事务。

跨存储恢复必须遵守以下不变量：

- 临时Chunk、Staging记录或未发布Manifest在恢复前均不可作为有效ArtifactRef被查询；
- Artifact发布、RunRecord事件追加、Catalog投影和Recording完成各自使用稳定操作身份，重放恢复操作必须幂等；
- Catalog可以从已发布Manifest与RunRecord重建；RunRecord物化视图只能由其append/finalize事件重建，Manifest只能补充其自身证明的Artifact事实，不能反向猜出Node、Effect或终态历史；任何路径都不得从Catalog猜测一个不存在的Manifest；
- 外部副作用不参与本地数据库/文件事务；崩溃窗口只能通过`ExternalEffectRecord`、证据级别、幂等查询和`unknown`显式表达，禁止宣称跨PLC与本地存储的原子提交；
- `RequiredEvidenceGapAfterActuation`一经形成即为追加事实；后续补录或人工确认通过Amendment/调和事件关闭处置，不得删除原缺口事件。

---

## 16. Replay 与可复现性

Replay Source 必须通过正式 Source 接口输出 DataObject，不绕过 Data Contract 或 Workflow Engine。

```text
ReplaySession
├── replay_session_id / source_recording_id
├── mode: realtime | accelerated | step
├── speed / start range
├── original → replay clock mapping
└── ReplayOrigin index
```

重放输出必须生成新的 `data_id`、`stream_id` 和流内 `sequence_id`，不能让新Run冒充原始发生。`ReplayOrigin`保留原 recording/data_id/stream/sequence/时间与ArtifactRef，并作为正式来源字段/lineage角色进入下游规格，不只写自由metadata。Replay使用新的单调`clock_domain_id`，按模式把原始相对时间映射到Replay时间；原始UTC、设备时间和时间质量作为来源事实保留。这样既不混淆lineage，也能让依赖时间间隔的算法重现原节拍。

Replay时间映射必须由版本化、可追踪的`ReplayClockMapping`描述，至少记录原始时间域、Replay时间域、锚点、速率/步进模式和不连续区间。暂停、seek、循环或step不得伪造原始连续单调时间；这些操作必须开启新映射段或新Replay Session，并使消费者能区分时间不连续。Replay读取到损坏、缺失或未保留载荷时必须产生结构化缺失事实，不得以空白帧或最近帧代替。

两种复现等级：

| 等级 | 要求 |
|---|---|
| Data Replay | 重放已保存的输入载荷、原始相对节拍和必要触发；新身份与原始身份通过ReplayOrigin关联 |
| Execution Reproduction | 还要求相同 Project/Recipe、插件/算法/模型/标定版本、Runtime构建、随机种子和确定性条件 |

若缺少某项，系统必须说明“只能数据重放，不能保证结果逐位相同”。GPU/DNN 非确定性、线程调度和外部 PLC/机器人状态都必须诚实登记，不能把“能打开录制包”描述成“完全复现现场”。

预 Gate 的候选数据可以标记 `DC-CANDIDATE-v0.1` 用于隔离 Spike，但只有使用已批准 Data Contract v1.0 重新生成或验证的数据，才能成为正式 Gate 证据。

---

## 17. 安全与访问边界

- Project/Recording 导入拒绝路径穿越、符号链接逃逸和未声明外部引用；
- Artifact 下载经过权限、范围、审计和大小限制；
- 插件只通过公开 Buffer/Artifact 能力访问授权数据，不获得 Artifact Store 根目录；
- 录制图像、条码、OCR 和生产编号可能包含敏感信息，Retention/Export Policy 必须可配置；
- 传输加密、静态加密和密钥管理属于部署安全规格，但 Manifest 必须能声明加密状态；
- 导出包携带来源、版本、校验和；签名是可选能力，不在未实现时伪装为可信。

---

## 18. 逻辑服务边界

QiVision 数据管理由多个窄服务协作，不由单个 `DataManager` 包办：

| 服务 | 职责 | 不负责 |
|---|---|---|
| Buffer Service | 分配、View/Lease、generation、存储域、跨进程Lease会话与隔离回收 | 持久化、Catalog查询 |
| Workflow Data Edges | Run 内有界传递和交付策略 | 长期保存 |
| Preview Service | 非阻塞抽取、LOD、限帧、Transport | 权威结果、生产背压 |
| Recording Service | 策略判定、独立 staging、分块提交 | Project编辑、查询UI |
| Artifact Store | 不可变载荷、完整性、内容寻址 | Run业务语义 |
| RunRecord Store | Run事件、终态、lineage索引、Artifact引用 | 大BLOB |
| Catalog | 查询索引和分页摘要 | 热路径路由、Artifact权威内容 |
| Retention Service | 水位、保留、Tombstone、安全清理 | 直接修改Run结果 |
| Replay Source | 读取Recording并产生正式DataObject | 绕过Workflow执行 |

初期这些服务可以同进程、同一部署包，但必须有独立模块/API/指标；未来拆成进程或远程存储时不改变上层语义。

---

## 19. 可观测性

至少记录：

| 范围 | 指标 |
|---|---|
| Production Pool | 总量、在用、等待、分配失败、租约时长、generation错误、suspect/quarantined Lease与隔离字节数 |
| Workflow Edge | 深度、等待、吞吐、超时、取消、丢弃（若允许） |
| Preview | try_acquire失败、复制字节/耗时、池占用、覆盖/丢弃、消费者停滞 |
| Recording | staging深度、编码/写入吞吐、落盘延迟、缺失范围、磁盘水位 |
| Artifact | 提交成功/失败、checksum错误、去重命中、临时块清理 |
| RunRecord | Started未终结数、恢复数、写入延迟、完整性状态 |
| External Effect | dispatch/ack/unknown/failed计数、确认语义、幂等查询/抑制、journal完整性、RequiredEvidenceGapAfterActuation |
| Catalog | 索引延迟、重建数、查询P95/P99 |
| Retention | 各Class字节数、清理数、Tombstone、受保护无法删除数 |

指标必须带 Runtime/服务实例和版本，避免多实例数据混在一起。

---

## 20. Gate A 最小验证

Gate A 不建设完整商业 Recording/Catalog，但必须验证不会把错误边界写进骨架：

1. Payload Seal后载荷写入失败；Publish前半成品不可被观察；Seal后放弃按原属Pool与Node Execution归因且只在全部holder释放后回收；Publish后Header、metadata、inline_fields、PayloadRef与逻辑载荷均不可变；旧generation访问确定失败；
2. 工作流热路径不经文件和数据库中转；
3. RunRecord 存 DataRef/ArtifactRef，不存大 BLOB；
4. Preview off / normal / slow / stopped / disconnected五组对照，并注入观察者回调挂起/阻塞；调度线程不得内联执行订阅者工作；
5. Preview 不增加生产 Buffer 等待事件；生产吞吐与 P95/P99 在预先登记的等价区间内；
6. Production、Preview、Recording Staging以及启用时的Plugin/Export Session预算和指标可以分别观测；
7. Viewer/Transport 断开时 Production Runtime 的 RunRecord 不缺失；
8. Runtime 在 RunRecord Started 后崩溃，重启能识别 incomplete Run；
9. Artifact 临时写入失败不会产生可查询的成功引用；
10. 同一Replay在Windows/Linux产生**结构等价**的DataHeader、lineage拓扑、节点终态与错误码；新生成ID/时钟域按测试向量映射，不做字节相等比较；
11. 数值结果只能按DC-14登记的ComparisonProfile判定；Gate A的Mock链路验证比较机制，不能据此宣称真实2D/3D/DNN算法已跨平台数值等价；
12. 隔离消费者崩溃时，确认进程死亡/映射关闭后容量可回收且无陈旧访问；消费者挂起但仍存活时，Lease进入suspect/quarantined或宿主被安全终止，绝不只凭心跳超时复用Production Buffer；会话专属区域换新region/epoch恢复服务时，旧区域仍保持隔离且不会被新句柄解释；
13. Actuation Result在RunRecord/Recording正常、变慢和失败三种注入下均不等待磁盘I/O；若测试显式的persist-before-actuate策略，其Deadline和失败动作可判定。
14. 模拟“命令已发出但确认丢失”时ExternalEffect为`unknown`且不会盲目重发；模拟“Actuation可能已生效+Required Recording失败”时产生可订阅、可查询的`RequiredEvidenceGapAfterActuation`并触发测试Project中登记的处置策略。

等价区间必须在测试前按硬件、构建模式和重复测量噪声登记；本文不凭空指定百分比。

---

## 21. 决策批准索引

`批准`列只是索引：`☐`表示未批准，`☑`必须指向长期Decision Record。记录须绑定本文版本/哈希、批准人、UTC时间和逐项结果；Reviewer PASS不构成批准。DM-L、DM-E与DM-S现已覆盖DM-1～DM-16；OD-1仍开放，且这些批准不单独解除Gate A其余入口。

| # | 决策 | 推荐值 | 批准 |
|---|---|---|---|
| DM-1 | 发布模型 | Payload只在Filling可写，Seal后载荷只读；DataObject在Publish前组装、Publish后整体逻辑不可变；Seal后未发布的载荷显式放弃并归因回收 | ☑ [DR-DM-L-001](./decisions/DR-DM-L-001.md) |
| DM-2 | 身份模型 | data_id、buffer_handle、artifact_id、content_hash 严格分离 | ☑ [DR-DM-L-001](./decisions/DR-DM-L-001.md) |
| DM-3 | 热路径路由 | 受控句柄沿有界 Workflow Edge 传递；不经全局 Data Manager/数据库 | ☑ [DR-DM-L-001](./decisions/DR-DM-L-001.md) |
| DM-4 | 生命周期 | View/Lease有限作用域；generation只检测安全释放后的陈旧访问；跨进程超时先隔离，只有确认死亡与映射关闭后才复用同一区域 | ☑ [DR-DM-L-001](./decisions/DR-DM-L-001.md) |
| DM-5 | 资源池 | Production、Preview、Recording Staging及按需Plugin/Export Session预算与队列隔离；共享Allocator必须证明Production保留能力不被侵蚀 | ☑ [DR-DM-L-001](./decisions/DR-DM-L-001.md) |
| DM-6 | 交付与多输入 | 七类标准Profile进入版本化Registry；各自声明背压与丢失；Admission与Completion分离；Actuation不等磁盘并产生单调ExternalEffect事实；多输入由ExecutionInputSet记录实际选择 | ☑ [DR-DM-E-001](./decisions/DR-DM-E-001.md) |
| DM-7 | 持久化引用 | 大载荷进入Artifact；RunRecord/Catalog只存摘要与DataRef/ArtifactRef，未保留或缺失必须显式 | ☑ [DR-DM-S-001](./decisions/DR-DM-S-001.md) |
| DM-8 | Artifact | Artifact与Manifest不可变、身份和内容哈希分离；只有Manifest原子发布后ArtifactRef才有效 | ☑ [DR-DM-S-001](./decisions/DR-DM-S-001.md) |
| DM-9 | RunRecord | Started先于Running可见；事件append/finalize且幂等；唯一终态；独立记录ExternalEffect与journal完整性；修正使用Amendment | ☑ [DR-DM-E-001](./decisions/DR-DM-E-001.md) |
| DM-10 | Recording | Required与Best-effort分开；accepted绑定有界预留，完整性按逻辑项判定；Actuation后Required失败产生RequiredEvidenceGapAfterActuation | ☑ [DR-DM-E-001](./decisions/DR-DM-E-001.md) |
| DM-11 | Catalog | 仅做可重建、可幂等投影的元数据索引，不进入热路径、不作为载荷唯一真相 | ☑ [DR-DM-S-001](./decisions/DR-DM-S-001.md) |
| DM-12 | Retention | 显式Retention Class、水位退化与Tombstone；OD-1关闭前只允许dry-run/隔离测试清理，不对生产Artifact自动物理删除 | ☑ [DR-DM-S-001](./decisions/DR-DM-S-001.md) |
| DM-13 | Replay | 区分Data Replay与Execution Reproduction；新身份/新时钟域及版本化ReplayClockMapping；缺失和时间不连续必须诚实声明 | ☑ [DR-DM-S-001](./decisions/DR-DM-S-001.md) |
| DM-14 | Preview隔离 | 非阻塞获取、独立池、有界latest-wins；压缩/IPC不持有生产租约 | ☑ [DR-DM-L-001](./decisions/DR-DM-L-001.md) |
| DM-15 | 崩溃一致性 | Chunk/Manifest、Run事件、Catalog投影与Recording完成分别幂等恢复；不完整数据不冒充成功；外部副作用不纳入伪分布式事务 | ☑ [DR-DM-E-001](./decisions/DR-DM-E-001.md) |
| DM-16 | Workflow观察端口 | Workflow Contract增设DataPublicationPort；只发布事实与受控获取能力；调度线程发布有界非阻塞且不内联订阅者工作；Profile分类仍归DM-6 | ☑ [DR-DM-L-001](./decisions/DR-DM-L-001.md) |

---

## 22. 下游规格与阻塞关系

DM-1 ~ DM-16 批准后，以下规格才能冻结：

- SDK Interface：Buffer Handle、View/Lease、Map/Unmap、generation；
- Workflow Contract：数据边容量、交付、背压、取消、ExternalEffect状态机与`DataPublicationPort`；
- Plugin Contract：Sink确认语义、幂等/回查能力与unknown边界；
- Platform Protocol：DataRef/ArtifactRef、Preview/Result/Recording、ExternalEffect/Evidence Gap服务面；
- Recording Format：Manifest、Chunk、Index、恢复与迁移；
- Project/Recipe Contract：ArtifactRef、Revision、Snapshot、Actuation与Required Evidence Gap处置策略；
- Storage MODULE：Artifact、RunRecord、Catalog、Retention 的实现边界。

可以并行调研数据库、文件格式和压缩库，但不得让某个产品的私有格式反向定义公共数据语义。

---

## 23. 评审清单

- [x] 同意不建设全局万能DataManager（[DR-DM-L-001](./decisions/DR-DM-L-001.md)）
- [x] 同意DataObject发布/放弃生命周期与发布后不可变（[DR-DM-L-001](./decisions/DR-DM-L-001.md)）
- [x] 同意逻辑身份、内存句柄和持久化身份分离（[DR-DM-L-001](./decisions/DR-DM-L-001.md)）
- [x] 同意Production/Preview/Recording核心资源及按需Plugin/Export Session资源隔离（[DR-DM-L-001](./decisions/DR-DM-L-001.md)）
- [x] 同意 Recording Required 与 Best-effort 的失败语义分开（[DR-DM-E-001](./decisions/DR-DM-E-001.md)）
- [x] 同意 RunRecord 不存大 BLOB，缺失载荷必须显式（[DR-DM-S-001](./decisions/DR-DM-S-001.md)）
- [x] 同意 Artifact 不可变、Manifest 原子发布（[DR-DM-S-001](./decisions/DR-DM-S-001.md)）
- [x] 同意 Artifact身份派生排除时间、位置和物理分块布局（[DR-DM-S-001](./decisions/DR-DM-S-001.md)）
- [x] 同意 Retention 只删除不可达内容，并将具体GC算法保留为OD-1而非假装已决定（[DR-DM-S-001](./decisions/DR-DM-S-001.md)）
- [x] 同意 Replay 分级，不夸大完全可复现性（[DR-DM-S-001](./decisions/DR-DM-S-001.md)）
- [x] 同意跨进程租约不能仅凭心跳超时复用内存（[DR-DM-L-001](./decisions/DR-DM-L-001.md)）
- [x] 同意Actuation关键路径不等待磁盘持久化（[DR-DM-E-001](./decisions/DR-DM-E-001.md)）
- [x] 同意ExternalEffect独立建模，且Actuation后Required Recording失败产生正式Evidence Gap事件（[DR-DM-E-001](./decisions/DR-DM-E-001.md)）
- [x] 同意DataPublicationPort作为DM-16单独批准（[DR-DM-L-001](./decisions/DR-DM-L-001.md)）
- [x] 同意Gate A增加Preview反压对照和最小崩溃恢复验证（[DR-DM-L-001](./decisions/DR-DM-L-001.md)）

---

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 Gate A批准状态同步 | DM-E由DR-DM-E-001、DM-S由DR-DM-S-001批准；DM-1～DM-16全部形成Gate A快照，OD-1与生产Artifact自动物理删除继续开放 |
| v0.1 Gate A独立审查修订 | 统一Recording完整性状态并将实现进度降为独立诊断；明确OD-1关闭前Normal/High Watermark也不得触发生产Artifact物理删除；DM-E/DM-S仍待Human批准 |
| v0.1 Gate A收口候选修订 | 为DM-E补七类Profile Registry、Admission/Completion分离、ExternalEffect单调事实、Run事件append/finalize和Required Recording容量承诺；为DM-S补Catalog幂等投影、Retention删除禁区、跨存储恢复不变量与ReplayClockMapping；九项仍待Human批准 |
| v0.1 DM-L批准前修订 | 区分Payload Seal、DataObject Publish与AbandonedBeforePublish；会话专属区域换新epoch但旧区域保持隔离；共享Allocator承担Production容量举证责任；DataPublicationPort发布不得在调度线程内联订阅者工作，并保留DM-6前向依赖 |
| v0.1 审查修订 | 补跨进程Lease存活性与安全回收；拆分Actuation与通知并禁止磁盘延迟进入控制关键路径；以ExternalEffectRecord和RequiredEvidenceGapAfterActuation处理外部副作用/Required Recording交叉失败；固定Artifact身份规范化子集；新增DM-16批准DataPublicationPort；将引用图GC算法登记为OD-1；Gate A接入DC-14等价规则 |
| v0.1 | 首版。定义 DataObject/三种引用、发布生命周期、热路径、有界数据边、资源池隔离、Artifact/RunRecord/Recording/Catalog/Retention/Replay、崩溃恢复和待批准项 |
