# R-BUFFER · Buffer Service 模块候选 v0.1

| 项目 | 值 |
|---|---|
| Module ID | `R-BUFFER` |
| 状态 | Proposed；仅供独立审查，不授权产品实现 |
| 目标平台 | Windows x64 / Linux x64 Runtime |
| 直接依赖 | `C-DATA`逻辑不变量、`R-BASE`基础机制；二者未批准部分不得被本文提前冻结 |
| 主要消费者 | R-WORKFLOW、R-PREVIEW、R-PLUGIN、R-ADAPTER、D-RECORDING、Viewer/Protocol数据面适配器 |

> R-BUFFER拥有短期大载荷的物理存储、受控访问和安全回收，不拥有DataObject业务语义、Workflow交付策略、Recording持久化或Viewer传输。`buffer_handle`只是定位候选，不是访问能力。

## 1. 目的

R-BUFFER为图像、Region、DepthMap、PointCloud、Tensor及其派生载荷提供有界、可观测、跨平台的Buffer Service：分配/导入、独占写入、Seal、只读Lease/View、存储域映射、generation失效检测、逻辑隔离资源池，以及受严格约束的跨进程导出会话。

本模块必须证明：

- 发布后内容不可被原地修改，旧引用不会读到新对象；
- 慢Preview、Recording或隔离插件不能借用并耗尽Production预算；
- 心跳超时不会被误当作“远端已停止读内存”；
- 2D/3D大载荷的复制、等待、隔离与回收成本可测；
- CPU/共享内存/GPU等位置差异不改变C-DATA逻辑语义，不支持的映射明确失败。

## 2. 非目标

R-BUFFER不负责：

- 定义DataHeader、DataRef、逻辑类型、坐标、单位、lineage或ComparisonProfile；
- 建设全局按`data_id`查询大载荷的DataManager或无限缓存；
- 决定Workflow边的wait/drop/fail/latest-wins策略或Run终态；
- 决定Preview的LOD/抽帧/压缩、Recording的Required/Best-effort或Artifact提交；
- 发现插件、监督进程、包装厂商SDK或推断设备Buffer生命周期；
- 定义SDK C ABI、Plugin ABI、Platform Protocol IDL或操作系统句柄线格式；
- 把WPF/.NET对象、VTK对象、D3D/Vulkan资源类型或厂商类型暴露到公共边界；
- 以“零拷贝”为未经测量的产品承诺；
- 通过GC、RAII析构或心跳超时假装已经证明跨进程读者停止访问。

任何要求R-BUFFER同时拥有业务对象注册表、传输、持久化和清理策略的提案都必须停止并拆回窄服务。

## 3. 公共边界

以下只冻结逻辑角色，不冻结C++签名、结构布局、原子算法或序列化编码。

| 候选角色 | R-BUFFER提供 | 不归R-BUFFER所有 |
|---|---|---|
| `BufferPool` | 显式池类别/预算内的`try_reserve`或带Deadline的有界预留 | 调用方为何等待/丢弃/失败 |
| `WriteLease` | 新物理内容的唯一写能力、有效区间和Seal入口 | DataObject的`data_id`与逻辑Publish时点 |
| `SealedBufferOwner` | Seal后只读物理内容的所有权锚点；可签发受控ReadLease | Workflow/DataObject的逻辑发布与交付 |
| `ReadLease` | 有限作用域只读访问权；显式复制才增加reader计数 | Workflow/Preview/Recording业务策略 |
| `BufferView` | 元素、维度、步长、Plane、有效范围、存储域和映射方式的受检视图 | C-DATA逻辑Schema和算法容差 |
| `BufferHandle` | `pool/slot/generation/runtime_epoch`等逻辑定位与陈旧检测 | DataRef、ArtifactRef或持久身份 |
| `StorageProvider` | CPU与共享内存等后端的私有适配点 | 具体OS/GPU/厂商对象进入公共API |
| `ExportSession` | 隔离进程专属区域、Capability、Lease状态与隔离回收 | Plugin/Protocol握手、进程监督与授权策略 |
| `PoolTelemetry` | 容量、占用、失败、等待、Lease年龄、陈旧访问、隔离字节等机械事实 | 告警阈值、业务KPI和Run处置 |

### 3.1 强制边界规则

1. `BufferHandle`、裸地址、共享内存名称或OS句柄本身都不是访问授权；成功取得有效Lease与受限映射后才能访问。
2. `BufferView`不独立延长存储生命周期；只能与拥有它的Lease/Mapping Guard一起移动，或经显式Lease复制跨线程交接，不能单独保存/传递裸地址。
3. `BufferRef`字段和ABI由SDK Interface/Plugin ABI冻结；本文只要求其能确定检查storage domain、generation和访问能力。
4. DataObject逻辑Publish与物理Buffer Seal相关但不是同一状态；R-BUFFER只保证物理写能力关闭和后续只读可见性，完全不知道DataObject何时Publish。
5. DataRef在Buffer回收后仍可存在；没有ArtifactRef或其他已批准持久来源时，R-BUFFER不承诺恢复载荷。
6. DataPublicationPort不由本模块拥有，且发布事实本身不取得Lease；消费者必须显式尝试获取或复制。

## 4. 依赖与模块交互

### 4.1 允许依赖

- C-DATA批准后的数据访问不变量和受控纯值描述；
- R-BASE的Clock/Deadline、Cancellation、Status/ErrorIdentity、StrongId和诊断入口；
- C++标准库与隐藏在私有实现内的跨平台分配/同步原语；
- Windows/Linux CPU内存与共享内存薄适配。

### 4.2 禁止依赖

- R-WORKFLOW、R-PREVIEW、R-PLUGIN、R-DEVICE、R-ADAPTER、D-*、Studio或Viewer的实现；
- WPF/.NET、Qt、VTK、D3D、Vulkan、CUDA、厂商相机SDK或算法库的公共类型；
- 数据库、文件格式、压缩编码、网络协议、Artifact目录或Project配置；
- 无界队列、进程级万能Allocator Singleton或跨池隐式借用。

### 4.3 允许依赖方向

```plantuml
@startuml
' UML 2.0 component diagram
title 4.3 允许依赖方向
skinparam shadowing false
skinparam componentStyle uml2
component "C-DATA invariants" as CDATA
component "R-BUFFER" as BUFFER
CDATA --> BUFFER
component "R-BASE" as BASE
BASE --> BUFFER
component "R-WORKFLOW" as WF
BUFFER --> WF
component "R-PREVIEW" as PREVIEW
BUFFER --> PREVIEW
component "R-PLUGIN / isolated Host" as PLUGIN
BUFFER --> PLUGIN
component "R-ADAPTER" as ADAPTER
BUFFER --> ADAPTER
component "D-RECORDING staging" as REC
BUFFER --> REC
@enduml
```

R-HOST负责构造池预算和StorageProvider组合；各消费模块决定自己的业务策略。R-BUFFER返回`exhausted/would_block/deadline/cancelled/stale/unsupported/quarantined`等事实，不替调用方决定Run或Job终态。

## 5. 内部划分

| 内部组件 | 职责 | 明确不负责 |
|---|---|---|
| Pool Registry | 已配置池实例、预算与统计；仅按窄句柄定位 | 按data_id全局查载荷 |
| Slot/Generation Manager | Slot状态、代次推进、ABA防护 | 撤销活跃读者 |
| Lease Manager | WriteLease、SealedBufferOwner、ReadLease与Mapping Guard | Workflow交付策略 |
| Descriptor Validator | 尺寸、Plane、步长、偏移、整数溢出与可访问范围 | 定义逻辑Schema |
| CPU Storage Provider | 对齐CPU分配、映射、回收 | GPU或远程传输 |
| Shared Memory Provider | 会话区域、只读导出与平台句柄私有适配 | Plugin/Protocol握手 |
| Export Lease Registry | holder/session/liveness状态和quarantine | 启停/杀死进程 |
| Telemetry | 池与Lease机械指标 | 告警/处置策略 |

不得让Pool Registry演化为全局DataManager，也不得让StorageProvider反向调用Workflow、Plugin或Recording服务。

## 6. 生命周期与状态

### 6.1 进程内Buffer状态

```plantuml
@startuml
' UML 2.0 state machine
title 6.1 进程内Buffer状态
hide empty description
skinparam shadowing false
[*] --> Free
Free --> Reserved: reserve current generation
Reserved --> Filling: exclusive WriteLease
Filling --> SealedReadOnly: validate + seal returns owner
SealedReadOnly --> DrainingReaders: owner released but leases / pins / mappings remain
SealedReadOnly --> Reclaimable: owner released and no remaining holders
DrainingReaders --> Reclaimable: all remaining holders released
Reclaimable --> Free: recycle and advance generation
Reserved --> Reclaimable: abort
Filling --> Reclaimable: abort and no readers
@enduml
```

- `Reserved/Filling`只有一个move-only WriteLease可以写；Seal前不得产生普通ReadLease，WriteLease不能复制成多个写者。
- Seal必须验证描述符与有效区间，并建立写入对随后读者可见的同步关系。
- Seal原子消费WriteLease并返回`SealedBufferOwner`；Seal后不得重新取得写映射，任何变换使用新Buffer，调用层负责生成新`data_id`。
- `SealedBufferOwner`是物理生命周期锚点；它可签发ReadLease，但不代表DataObject已Publish。调用层可在逻辑对象中持有该锚点或等价受控所有权。
- Owner释放会原子关闭从Handle/Owner取得新**根ReadLease**的入口；若仍有Lease、Pin或Mapping，状态进入`DrainingReaders`而非“无主可回收”。每个剩余holder继承其所持资源的释放责任，必须保留`holder_component/session`与父Lease来源供诊断；R-BUFFER报告最长holder和未释放资源，故障/重启处置仍归R-HOST及对应消费模块。
- 已在线性化点前成功取得的ReadLease仍保有完整只读能力：可以建立不超出该Lease作用域、继承同一holder责任链的Mapping Guard，并正常read/unmap/release。Owner释放不得撤销这些合法读者。
- 进入`DrainingReaders`后不得duplicate ReadLease或创建生命周期独立于既有ReadLease的新Pin；Mapping只借用既有Lease、不得延长生命周期。Owner释放与root-acquire/duplicate/Pin/map并发必须有明确线性化结果：在线性化点前成功的操作继续有效并计费，之后发起的新root/duplicate/Pin失败；map按其父ReadLease是否已在线性化成功判定。
- 只有Owner、ReadLease、Pin、Mapping和跨进程安全状态全部归零后才进入Reclaimable。
- generation只在确认可回收后推进；宽度耗尽/回绕不得使旧句柄重新有效，可永久退役Slot或切换新epoch。

### 6.2 本地Lease/View

- ReadLease默认move-only；需要并行读者时通过显式`duplicate`增加reader计数，其数量和最长持有时间可观测。
- View由不可分离的Mapping Guard持有Lease或等价reader token。旧Handle重新map必须确定性失败；已经交给进程内调用者的原生指针在Guard销毁后继续解引用属于契约违规，C++无法普遍拦截，必须以作用域API、Debug poison/quarantine、ASan及测试尽早发现，不能在文档中虚构“每次CPU load都可检测”。
- RAII是进程内便捷机制，不是跨进程协议。线程挂死或调用者长期不释放时，内存不能被强制复用；宿主根据指标进入故障/重启策略。
- Pin与普通Lease分别预算；任何用于DMA/GPU/外部库的Pin都必须声明Owner、字节数和Deadline。Deadline用于拒绝新Pin、诊断与触发Owner故障策略，不授权R-BUFFER在外部访问仍可能发生时强制unpin/复用。

### 6.3 跨进程Export Lease

默认情况下Viewer/Transport和普通隔离Plugin Host只读取Preview/Plugin Staging/会话专属导出区，不跨进程持有Production Lease。

```text
CrossProcessLease
├── lease_id / buffer_handle / generation / runtime_epoch
├── holder_process_identity / holder_session_id
├── issued_at / deadline / heartbeat / liveness_epoch
├── mapped_region_id / access_capability / access_mode
└── state: active | suspect | revoking | reclaimed | quarantined
```

`holder_process_identity`不能只使用可复用PID；必须含创建身份或不可伪造会话nonce。

状态规则：

1. 心跳丢失、Deadline到期或进程无响应先进入`suspect`，停止续租和新Capability发放。
2. 超期本身不证明CPU已停止读取，不得仅因此推进generation或覆盖该区域。
3. 经进程Supervisor批准进入`revoking`只表示正在撤销Capability/终止Host；在死亡和映射关闭得到确认前仍不得复用。
4. 只有确认持有进程已退出/被安全终止且相关映射由OS/宿主关闭，才能把同一物理区域进入`reclaimed`并复用。
5. 无法确认安全时进入`quarantined`；即使决定永久废弃整个会话专属区域，也只能新建不同region/epoch恢复服务，旧区域在远端映射可能存在期间仍不得称为reclaimed或复用。
6. quarantine达到预算时拒绝新Export并通知R-HOST/R-PLUGIN采取熔断、终止Host或明确失败；不得借用Production Pool掩盖损失。
7. 强制终止、隔离和回收必须记录holder、session、原因、时间、字节数与证明来源，不能伪装成正常release。
8. Runtime Host崩溃后，新Runtime使用新`runtime_epoch`和新区域；不能把旧共享区域中的句柄重新解释为当前Buffer。

Lease Deadline和heartbeat年龄都由Host本地单调Clock判断；远端进程上报的墙钟/单调钟只作诊断，不能直接与Host Deadline比较或成为安全回收证明。

quarantine同时具有两套不能互相替代的记账：

- **故障预算**：按holder/session与Export策略累计`quarantine_bytes`，用于熔断、拒绝新Export和事故处置；
- **物理容量损失**：区域仍归其`origin_pool_id`，必须从`in_use`原子转入`capacity_lost_to_quarantine`，并持续排除在可分配容量之外，直到同一物理区域满足安全回收证明；不得再次扣减`free_allocatable`，也不得把它重分类到Plugin/Export账本后让Production容量衰减失去归因。

若共享Arena无法把被隔离物理页准确归因到原始Pool reservation，或无法证明Production保留能力仍成立，就必须采用物理分区、Production预分配或独立Export区域。quarantine预算“尚未超限”不代表原属池健康；任一原属池低水位仍按自身容量策略处理。

每个Pool必须维护互斥容量分类并满足守恒关系：

```text
configured_capacity
  = free_allocatable
  + in_use
  + reserved_not_filled
  + capacity_lost_to_quarantine
  + provider_unavailable
```

`allocatable_capacity`在本文专指`free_allocatable`，不是配置上限。区域由active/in-use进入quarantined时，从`in_use`转入`capacity_lost_to_quarantine`，不得再次从`free_allocatable`扣减；安全reclaimed后从lost转入free或按正常provider退役进入`provider_unavailable`。所有转换必须保持等式，四舍五入/对齐开销也要归入明确互斥分类，不能成为“消失字节”。

若需表达池在故障后的有效上限，使用独立派生量：`effective_capacity = configured_capacity - capacity_lost_to_quarantine - provider_unavailable`。它不能与`free_allocatable`同名，也不能作为第二套独立计数来源。

## 7. 资源池、背压与数据访问

### 7.1 逻辑隔离池

| Pool Class | 主要用途 | 满时机械行为 |
|---|---|---|
| Production | 采集、算法输入输出、Workflow热路径 | 返回有界失败/等待结果，业务决策归Workflow/调用方 |
| Preview | LOD、缩略图、字段裁剪、压缩前数据 | `try_reserve`失败；Preview丢弃策略归R-PREVIEW |
| Recording Staging | 编码/分块/写入前副本或独立Pin | 返回容量事实；Required/Best-effort归D-RECORDING |
| Plugin/Export Session | 隔离插件与跨进程会话副本/映射 | 按调用Deadline失败、quarantine或熔断 |

底层分配器可以复用，但四类预算、等待队列、指标和所有权必须逻辑独立。共享Arena不得通过隐藏reserve、碎片、缓存或quarantine重分类使Preview/Export耗尽已登记的Production保留能力；若实现无法证明这一点，就必须采用物理分区、Production预分配或独立Export区域。未经明确、可审计的宿主策略不得跨池借用；Gate A默认不借用。

### 7.2 预留与等待

- 所有可能等待的操作都必须携带Deadline与Cancellation；禁止无界等待。
- `try_reserve`不等待，返回明确容量事实；调用方不能通过自旋把它变成隐式无限等待。
- reserve成功必须返回可进入Filling的实际WriteLease，而不是仅增加一个未来仍可能被其他池抢走的账面计数；操作系统级灾难性OOM另按Fatal/Host策略处理，不能伪装成正常池借用。
- 取消/到期不等于分配器可以撤销已发给其他调用者的Lease。
- 大对象申请失败不得触发隐藏的全局缓存清扫、同步磁盘I/O或借用其他池。
- 池预算至少按字节和对象数约束；仅按对象数会被超大点云绕过。

### 7.3 Descriptor与映射安全

- 在分配或导入前验证维度乘法、Plane offset、stride、元素宽度、对齐和总字节数，所有计算检查整数溢出。
- View只暴露声明的有效范围；padding、前一代内容和未初始化尾部不能经跨信任边界泄漏。
- CPU不可映射的Storage Domain必须明确返回`unsupported_mapping`，不得给出伪CPU地址。
- 多Plane/SoA/AoS布局的逻辑意义归C-DATA/SDK规格；R-BUFFER只验证物理范围互不越界并按批准描述映射。
- 共享内存导出默认只读、最小范围、会话化Capability；禁止依赖可猜测全局名称作为授权。

### 7.4 外部/厂商Buffer

首版默认在厂商回调有效期内复制到平台拥有的Production或Ingress Buffer。未来外部内存Import必须单独证明：Owner与deleter唯一、生命周期覆盖全部Lease、回调返回后仍合法、Seal/只读语义可执行、异常/崩溃可回收、存储域映射受检。外部release必须经声明的执行上下文调用，回调本身`noexcept`且有界；R-BUFFER不得直接包含厂商SDK调用。证明不足时必须复制，不能用持有已归还厂商Buffer实现伪零拷贝。

### 7.5 Preview与Recording隔离

- Preview只短期获取Production ReadLease；先成功预留Preview容量，在有界预算内复制/LOD，然后立即释放Production Lease。
- 后续压缩、IPC、Viewer等待和GPU上传只使用Preview/Export资源。
- Recording编码、分块和磁盘I/O只使用Recording Staging资源；不得在调度线程持有Production Lease等待磁盘。
- R-BUFFER提供机制与计数，不拥有latest-wins、Required Recording或Finalization策略。

## 8. 错误、恢复与诊断

R-BUFFER报告稳定事实而非业务动作：无效描述符、容量不足、WouldBlock、Deadline到期、取消、陈旧generation、错误Storage Domain、非法映射、Seal后写入、Lease仍活跃、导出会话可疑/隔离、Capability无效和内部不变量失败。

- 任何失败都不得返回“看起来有效”的空指针/零长度成功View。
- 资源不足不会自动重试；调用方结合Deadline、幂等性和交付策略决定。
- 检测到陈旧/越界/双重释放属于结构化事故，不能只在Debug日志出现。
- 无法证明安全的内存宁可quarantine并明确降级，也不能冒险复用。
- Fatal/Crash策略与进程监督归R-HOST；R-BUFFER只提供事实与受控清理入口。

## 9. 性能、容量与可观测性

不得预先编造固定时延。Gate A在登记硬件/构建上测量：

| 范围 | 必须记录 |
|---|---|
| 每个Pool | 总/可分配/在用/峰值字节与对象、等待、失败、碎片/size class、`capacity_lost_to_quarantine` |
| Lease | 数量、P50/P95/P99持有时长、Owner已释放后的draining数量/字节、最长holder、过期、错误释放 |
| Generation | 推进次数、陈旧访问、Slot退役、epoch变化 |
| Mapping/Copy | map/unmap时延、复制次数/字节/带宽、非预期复制 |
| Cross-process | active/suspect/quarantined、故障预算隔离字节、按origin pool归因的物理容量损失、回收证明、会话终止 |
| 稳态 | 30分钟内存、句柄、映射、线程与池容量趋势 |

Pool指标使用有界pool/storage-domain分类；`holder/session/lease_id`只进入受控诊断或Trace，不得成为无限Metric Label。

测试载荷至少覆盖2D 4096×3000与300万/500万点的organized/unorganized点云、NaN无效点及XYZ/RGB/Normal/Confidence组合。静态驻留不能代替1/5/10/30 Hz动态替换。首版允许一次有界CPU复制；是否优化必须由复制字节、生产等待和总吞吐证据决定。

## 10. 构建、测试与Conformance

### 10.1 候选目标

- `qivision_runtime_buffer`：平台无关核心；
- `qivision_runtime_buffer_win` / `_linux`：私有StorageProvider；
- `qivision_buffer_contract_tests`：确定性状态/描述符/租约测试；
- `qivision_buffer_stress_tests`：并发、崩溃、容量与稳态测试。

根CMake依赖只能由Integrator在契约批准后加入。本MODULE不授权创建产品Target。

### 10.2 最小Conformance场景

| ID | 场景 | 必须结果 |
|---|---|---|
| BUF-CF-01 | Seal后尝试写映射 | 明确拒绝；原内容不变 |
| BUF-CF-02 | Slot回收后使用旧Handle/Lease | 确定性stale失败，不读到新数据 |
| BUF-CF-03 | generation接近表示上限 | 不静默回绕；旧Handle永不复活 |
| BUF-CF-04 | View/原生地址试图脱离Mapping Guard保存 | API阻止正常复制；故意违规由Debug/ASan测试发现，不承诺拦截任意失控CPU load |
| BUF-CF-05 | 维度/stride/plane乘法溢出 | 分配/Import前拒绝，无越界映射 |
| BUF-CF-06 | Seal与多线程Read并发 | 读者只看到完整发布内容，内存顺序正确 |
| BUF-CF-07 | Preview Pool耗尽/消费者停滞 | Production预算不减少，Production等待不增加 |
| BUF-CF-08 | Recording Staging耗尽 | 返回容量事实；不隐式借Production或等待磁盘 |
| BUF-CF-09 | 隔离插件正常退出并关闭映射 | 会话资源安全回收，generation随后可推进 |
| BUF-CF-10 | holder心跳停止但进程仍存活 | 进入suspect/quarantined，不复用同一区域 |
| BUF-CF-11 | holder崩溃且已确认映射关闭 | 容量可恢复，无旧读者读新generation |
| BUF-CF-12 | PID复用/旧session重放Capability | process identity/nonce/epoch校验拒绝 |
| BUF-CF-13 | Runtime重启后收到旧Handle | runtime_epoch不匹配，确定性拒绝 |
| BUF-CF-14 | 厂商回调返回后读取未证明Import | 认证失败或走复制路径，不保留失效指针 |
| BUF-CF-15 | Untrusted Export读取未写padding | padding被裁剪/清理，不泄漏前一代内容 |
| BUF-CF-16 | 共享内存名称可猜但无Capability | 无法映射或读取 |
| BUF-CF-17 | 带Deadline的reserve取消/到期 | 有界返回且不泄漏预留容量 |
| BUF-CF-18 | Windows/Linux执行同一状态向量 | 离散状态/错误/代次映射结构严格等价 |
| BUF-CF-19 | Preview off/normal/slow/stopped/disconnected | 五组均不把Viewer行为传入Production Pool |
| BUF-CF-20 | 30分钟动态2D/3D压力与重复进程故障 | 无持续容量递减；quarantine与失败均可解释 |
| BUF-CF-21 | 最后一个Owner释放与新ReadLease获取并发 | 获取要么原子成功并保持Slot，要么失败；不得出现UAF、双回收或复活旧generation |
| BUF-CF-22 | Production来源的例外Export区域反复进入quarantine | 故障预算与原属Production物理容量损失同时增加；低水位可归因，不通过重分类掩盖衰减 |
| BUF-CF-23 | Owner先释放而ReadLease/Pin仍存活 | 进入DrainingReaders、关闭新获取并保留holder责任链；最后holder释放后才回收 |
| BUF-CF-24 | ReadLease已取得→Owner释放→map/read/unmap/release | 合法Lease完整可读，Mapping不延长作用域；Owner释放不撤销活读者 |
| BUF-CF-25 | Owner释放与root acquire/duplicate/Pin/map并发 | 每项按单一线性化点成功或失败；无部分能力、UAF、责任洗白或无界扩散 |
| BUF-CF-26 | active区域进入quarantine后再安全reclaim | 容量在互斥分类间守恒转移，不双扣free；reclaim后恢复或明确provider退役 |

内存与并发审查等级为L3；需Sol XHigh独立Reviewer。工具通过不等于人类批准。

## 11. 兼容、升级与迁移

- Gate A前内部C++ API可演进，不承诺跨编译器ABI。
- SDK/Plugin/Protocol冻结Handle或Descriptor前，必须引用C-DATA与本MODULE不变量，并独立版本化物理布局。
- 新Storage Domain通过Capability与显式unsupported行为加入，不能改变已有CPU/shared-memory语义。
- 跨版本共享内存必须先完成握手与布局兼容检查；不得把旧区域按新结构直接解释。
- Pool配置迁移不能合并预算类别或静默降低安全隔离。

## 12. 安全与跨平台

- 所有外部Descriptor/offset/stride/count按不可信输入校验，防止整数溢出、越界和重叠别名。
- 共享内存Capability按最小权限、只读优先、会话范围和有效期发放；日志不得泄漏可复用Token/句柄。
- 跨信任边界防止残留数据泄漏：精确导出有效范围，必要时清零padding/未覆盖区域。
- 每个插件/会话有独立字节、对象、Pin、Lease和quarantine上限，防止资源耗尽攻击。
- Windows HANDLE与Linux fd/memfd等只存在私有Provider/传输适配层；上层只观察统一状态。
- 不支持的平台能力明确降级/失败，不用条件编译偷偷改变生命周期语义。

## 13. Agent写集与并行规则

未来实现应按写集拆分：

| Work Item | 唯一写集候选 |
|---|---|
| Buffer Core | `runtime-cpp/buffer/core/**`、`tests/contract/buffer/core/**` |
| CPU Provider | `runtime-cpp/buffer/providers/cpu/**`、对应测试 |
| Shared Memory Provider | `runtime-cpp/buffer/providers/shared-memory/**`、对应平台测试 |
| Cross-process Lease | `runtime-cpp/buffer/export/**`、故障注入测试 |
| Conformance | `tests/contract/buffer/**`、`artifacts/evidence/A-202/**` |

公共Handle/Descriptor、根CMake、Error Model和IDL由Integrator/契约Editor独占。实现Agent不得为通过测试顺手放宽C-DATA、DM-4或跨进程安全规则。

## 14. 完成定义

MODULE候选完成不等于A-202完成。进入产品实现前至少满足：

- [ ] DC-12、DM-1～DM-5、DM-14及相关SDK/Plugin物理接口获得适用批准；
- [ ] Handle/Lease/View/Seal/Storage Domain机器定义只有一个Owner；
- [ ] 四类Pool预算和指标隔离可执行；
- [ ] BUF-CF-01～26形成自动化或明确故障注入证据；
- [ ] 心跳超时仍存活、进程崩溃、PID复用和Runtime重启均不产生不安全复用；
- [ ] Preview五组对照与30分钟动态2D/3D资源稳定性通过预登记判据；
- [ ] Windows/Linux受支持Profile语义一致；
- [ ] 独立L3 Reviewer PASS且Evidence Manifest绑定审计提交；
- [ ] Human Owner只批准明确条款，不把Reviewer PASS转换为契约批准。

## 15. 未决问题

| ID | 问题 | 推荐候选 | 决定时点 |
|---|---|---|---|
| RBUF-OD-01 | BufferHandle逻辑组成、generation宽度与回绕 | 至少pool/slot/generation/runtime_epoch；永不静默回绕，布局由SDK/Plugin规格冻结 | A-202机器定义前 |
| RBUF-OD-02 | 首版Storage Domain | CPU owned + session shared memory；GPU明确unsupported，后续Provider扩展 | D8-B/A-303之后 |
| RBUF-OD-03 | Pool size class、对齐与NUMA策略 | 先以登记载荷/硬件基准选择，不在架构猜固定对齐或块大小 | A-202 Spike前 |
| RBUF-OD-04 | 是否公开带等待的reserve API | 保留`try_reserve`与显式Deadline/Cancellation的bounded reserve；禁止无界重试 | Workflow/SDK接口冻结前 |
| RBUF-OD-05 | ExportSession Capability与共享句柄传递Owner | R-BUFFER拥有Lease状态；R-PLUGIN/C-PROTOCOL拥有授权和Wire握手，单一生成描述 | Plugin/Protocol机器定义前 |
| RBUF-OD-06 | 外部/厂商内存Import | Gate A默认复制；认证Import作为独立Capability与故障测试，不作为通用默认 | R-ADAPTER实现前 |
| RBUF-OD-07 | GPU共享资源归属 | R-BUFFER定义StorageProvider约束，V3D/算法后端拥有具体GPU同步；不得锁死D3D/Vulkan | D8-B与GPU算法需求明确后 |
| RBUF-OD-08 | 跨信任边界清零/完全覆盖证明 | Export默认精确复制或清零；“完整覆盖免清零”仅限可验证Provider能力 | 首个隔离插件前 |

上述推荐值均未批准。它们会影响ABI、内存安全、容量或跨进程安全，普通Builder不得在实现中默认拍板。

## 变更记录

| 版本 | 内容 |
|---|---|
| v0.1有限复审修订 | 保留既有ReadLease在DrainingReaders中的完整map/read能力，冻结并发线性化原则；增加Pool互斥容量守恒式与quarantine/reclaim转移；Conformance增至26项 |
| v0.1复审修订 | 区分quarantine故障预算与原属池物理容量损失；增加DrainingReaders与剩余holder责任链；Conformance增至23项 |
| v0.1候选 | 定义R-BUFFER职责、Handle/Lease/View边界、四类逻辑池、Seal与generation状态机、跨进程suspect/quarantined安全回收、Descriptor/外部内存安全、21项Conformance与8项未决问题 |
