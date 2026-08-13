# QiVision Workflow Contract Minimal Candidate

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | **A-102 Gate A最小范围已批准：DR-WORKFLOW-GATEA-001；不是完整Workflow Contract v1.0** |
| 日期 | 2026-08-12 |
| 契约等级 | 五项长期契约之一 `C-WORKFLOW` 的 Gate A 前置候选 |
| 目标工作项 | `A-102 Minimal Workflow Contract` |
| 上游主干 | [总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md) |
| 上游依赖 | [Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md)、[数据模型与数据管理架构候选](./QiVision_数据模型与数据管理架构_v0.1.md) |
| 工程边界 | [模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md) |
| Gate 入口 | [Gate A 实施准备与任务依赖](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md) |
| 机器候选 | [`contracts/workflow`](../../contracts/workflow/README.md) · [Conformance向量](../../tests/contract/workflow/conformance-vectors.json) |

> **本文档的性质**：本文与`contracts/workflow/**`共同构成由[DR-WORKFLOW-GATEA-001](./decisions/DR-WORKFLOW-GATEA-001.md)批准的`A-102` Gate A最小范围快照；它不是完整Workflow Contract v1.0。`WF-xxx`是稳定条款ID；机器Schema只投影本文逻辑语义，不得反向改写条款。
>
> **批准边界**：DC-1～DC-14已由Data Contract v1.0冻结；DM-1～DM-16分别由[DR-DM-L-001](./decisions/DR-DM-L-001.md)、[DR-DM-E-001](./decisions/DR-DM-E-001.md)与[DR-DM-S-001](./decisions/DR-DM-S-001.md)批准。A-102仅按DR-WORKFLOW-GATEA-001列出的Gate A范围生效；该批准不冻结线程、队列、IDL/ABI、Transport、容量或时长数值，也不单独授权A-2xx生产实现。

---

## 1. 权威范围与非范围

### WF-001　权威范围

本契约候选只负责以下跨实现必须一致的**工作流执行语义**：

- Inspection Pipeline 的节点、端口、强类型 DAG 与校验结果；
- Run 与 Node Execution 的状态和可观察事实；
- 有界数据边的交付、背压、丢失、取消与超时语义；
- 多输入节点每次调用的 `ExecutionInputSet`；
- 显式重试与外部副作用的不确定性边界；
- 经DM-16批准责任边界、仍须A-102冻结机器定义的`DataPublicationPort`；
- Workflow Engine 向 RunRecord、Protocol、Preview、Recording 和 Sink/Plugin 暴露的最小事实面。

本候选不得自行批准其上游 DC/DM 决策，也不得替代 Plugin、Project/Recipe、Platform Protocol 或 Recording Format Contract。

### WF-002　明确非范围

以下内容不由本契约冻结：

- Studio 节点画布、WPF 控件、布局与编辑交互；
- C++ 类布局、C ABI、IDL、序列化编码、共享内存描述符和线程模型；
- 调度算法、线程池、锁、协程、进程隔离或传输技术；
- 队列容量、Deadline、重试次数、优先级或吞吐阈值的具体数值；
- 具体算法、相机、PLC、机器人、MES/SCADA 或厂商 SDK；
- Project/Recipe 的参数值、部署策略和处置策略 Schema；
- Plugin Manifest、SPI、隔离等级与 Sink 的设备专用确认实现；
- RunRecord、Artifact 或 Recording 的物理存储布局。

这些实现或配置不得反向改变本文的公共语义。

### WF-003　逻辑语义与物理表示分离

本候选中的结构块只表示**必需的逻辑事实**，不是字段编号、内存布局或线格式。机器可读 Schema/IDL/公共头只能在对应权威契约获批后冻结；任何示例名称都不得被实现者擅自升级为唯一编码。

---

## 2. 执行模型

### WF-010　Job Orchestration 与 Inspection Pipeline 分离

`Job Orchestration` 负责等待、触发、循环、流程级重试、配方切换、异常恢复和生产策略；`Inspection Pipeline` 负责一次检测的数据处理。两者必须使用不同的模型：

- Job Orchestration 可以用状态机、Control 节点或子流程显式表达循环；
- Inspection Pipeline 必须是有向无环图，不得以回边暗中表达循环或无限重试；
- 一次 Job 周期可以启动一次或多次明确标识的 Run，但每次 Run 的事实必须可独立追踪；
- Project/Recipe Contract 负责“使用什么定义和参数”，Workflow Contract 负责“如何执行”。

**待定 `WF-OD-01`**：Job Orchestration 的完整状态机和持久化边界不属于本最小候选；A-102 只需保证它不会被塞入 Inspection DAG。

### WF-011　Graph Revision 与 Run Snapshot

Run 必须绑定启动时的不可变 Workflow Revision 和 Project/Recipe Snapshot 引用；运行中对编辑工作副本的修改不得改变已启动 Run。Revision、Snapshot 的物理字段和迁移由 Project/Recipe Contract 定义。

### WF-012　DAG 校验

进入 `Ready` 前必须完成可判定的图校验，至少覆盖：

- 节点与端口 ID 在该 Revision 内可唯一定位；
- Inspection Pipeline 不存在环；
- 每条连接的方向、数据类型约束和端口基数兼容；
- 必需输入已连接或具有由 Project/Recipe 明确提供的合法来源；
- 所引用节点能力、契约版本和资源可用性能够被校验；
- 外部副作用节点存在明确 Deadline、确认能力和失败策略引用。

校验失败必须产生结构化诊断，不得尝试猜测连线、类型转换或缺失资源。

**待定 `WF-OD-02`**：端口类型约束表达式、泛型/联合类型和隐式转换规则由 A-102 与 Data Contract/Plugin Contract 协同起草；本候选不允许默认隐式数值或坐标转换。

---

## 3. 节点、端口与一次调用

### WF-020　节点执行角色

最小执行角色为 `Source`、`Process`、`Sink`：

- `Source` 通过正式数据源接口发布 DataObject；Replay Source 不得绕过 Workflow Engine；
- `Process` 只根据本次 `ExecutionInputSet`、已发布参数快照和声明能力产生输出与执行事实；
- `Sink` 消费结果或产生外部副作用，必须遵守 WF-080 ~ WF-083。

节点角色不是插件类型、装载单元或实现语言。一个插件可以提供多个节点，一个节点也不得通过私有类型泄漏插件实现。

### WF-021　端口契约

每个端口至少具有稳定 `port_id`、方向、Data Contract 类型约束、必需/可选属性和基数语义。每条连接必须引用源输出端口与目标输入端口。端口不得以自由 metadata 代替应进入 Data Contract、Workflow Contract 或 Project/Recipe Contract 的核心字段。

### WF-022　Node Execution 身份与输入冻结

每次节点调用必须有独立的 `node_execution_id`，并在开始执行前冻结其 `ExecutionInputSet`。重试不能覆盖先前尝试；每次尝试都必须产生新的执行身份或可唯一定位的 attempt 身份，并保留与原调用的关系。

输出 DataObject 的直接 lineage 必须引用本次实际使用的输入，而不是仅引用图定义上的上游端口。

**上游状态**：DataRef、producer和lineage的权威语义来自已批准的DC-13；本候选仍须在A-102中落地机器字段、版本规则和Conformance，不能因上游获批而冒充Workflow Contract已批准。

---

## 4. 多输入选择

### WF-030　`ExecutionInputSet`

多输入节点每次调用必须形成可追踪的运行时信封：

```text
ExecutionInputSet
├── run_id / node_execution_id
├── named_inputs[]: input_port_id + role + DataRef
├── selection_policy_id + version
├── reference_event_time + clock_domain
├── synchronization_quality + observed_skew
└── missing_or_late_decisions[]
```

该结构记录“本次实际选择了什么”，不承载图像、点云等大载荷，也不改变 DataObject 所有权。

### WF-031　跨流选择规则

- 不同 `stream_id` 的 `sequence_id` 不得直接比较或按相等值配对；
- 选择可以依据兼容时钟域、时间质量、触发 ID 或明确设备同步事实；不能伪造共同时间；
- `wait`、`drop`、`fail`、`use-latest` 等行为必须由端口或节点引用显式、版本化的选择策略；
- 缺失、迟到、丢弃和超时必须进入 `ExecutionInputSet`、Node Execution 与指标；不得使用空 DataRef 或伪造时间掩盖；
- 输出 lineage 和 RunRecord 必须引用实际输入集合。

**上游状态**：DC-9、DC-10、DC-13与DM-6均已批准；A-102按本快照投影Data Contract v1.0的时间、事件语义、映射、lineage及交付策略。

**待定 `WF-OD-03`**：最小选择策略的规范参数、冲突优先级和确定性要求尚未冻结，不得由调度器私自创造全局默认值。

---

## 5. 状态、取消、超时与重试

### WF-040　执行控制状态与 Run 终态

主干中的状态图描述 Workflow 执行控制器：

```text
Created -> Ready -> Running -> Completed | Failed | Cancelling
Cancelling -> Cancelled
Failed -> Ready        （显式 Reset 后准备新的 Run）
Completed -> Ready     （准备下一周期的新 Run）
```

- `Created`：执行控制器已创建，但尚未证明可启动；
- `Ready`：图、版本与启动前条件已校验，可以创建一次新的 Run；
- `Running`：当前 Run 已经开始正式执行；
- `Cancelling`：已接受取消请求，停止产生新的可避免工作并等待在途节点收敛；
- `Completed`、`Failed`、`Cancelled`：当前 Run 的终态，同时也是控制器下一步转换的依据。

`Completed/Failed -> Ready` 是控制器准备下一次执行，不是旧 Run 从终态复活。每次从 `Ready` 启动都必须创建新的 `run_id`；Reset、重试或下一周期不得覆盖旧 RunRecord。Gate A对取消采用更保守的规则：只有在`Cancelled`终态已可观察后执行显式Reset，控制器才能回到`Ready`；取消后的再次启动仍必须创建新Run，禁止复用被取消的`run_id`。该规则由WF-OD-06状态竞争/恢复表同步冻结。

### WF-041　Node Execution 状态

最小节点状态候选为：

`Idle · Waiting · Running · Succeeded · Failed · Skipped · Cancelled · TimedOut`

节点状态必须进入可查询执行事实；不得把失败、取消和超时折叠为同一种结果。`Skipped` 必须带可判定原因，例如上游终态、条件分支或已接受取消，而不能表示“没有记录”。

### WF-042　取消语义

- 取消是显式请求和可观察状态转换，不保证瞬时终止；
- 调度器收到取消后不得启动不再需要的新节点；已运行节点必须通过声明的取消能力协作收敛；
- 节点忽略取消、资源未释放或副作用状态不确定时，Run 不得伪装成正常 `Cancelled`；
- 已经发生或可能发生的外部副作用不会因取消而回滚，必须保留 External Effect 事实；
- 取消传播、资源释放与最终状态必须可测试。

### WF-043　超时与 Deadline

超时必须引用明确作用域，例如边等待、节点调用、Run 或外部副作用；不得只有一个平台全局隐式超时。超时判定必须基于适合间隔计算的时钟域，并记录实际触发作用域。任何具体时长属于 Project/Recipe、部署或节点能力配置，不在本契约写死。

节点超时与取消请求是不同事实：超时可以触发取消流程，但最终必须保留 `TimedOut` 原因及取消/终止结果。

**上游状态**：时钟域、时间质量、事件语义和映射依赖已批准的DC-9/DC-10；字段机器编码仍由A-102定义并评审。

### WF-044　重试语义

- Inspection DAG 不得自动产生未声明重试；
- Job、节点或 Sink 重试必须引用显式策略，并为每次尝试保留身份、输入、结果和错误；
- 重试不得覆盖上一尝试的 Node Execution 或 External Effect 事实；
- 对外部副作用的重试必须先满足 WF-082 的幂等/回查条件；状态为 `unknown` 时不得盲目重发；
- 重试耗尽后的 Run/Job 行为必须引用 Project/Job Policy，不得由实现临时决定。

**待定 `WF-OD-04`**：策略 Schema、退避算法和允许重试的错误分类由 Workflow、Project/Recipe 与 Plugin Contract 联合细化；本候选不指定次数或时间数值。

---

## 6. 有界边与交付 Profile

### WF-050　每条边必须显式交付

每条运行时数据边必须有有界容量和版本化 `delivery_profile`。Profile 至少表达：

- 是否允许丢弃；
- 满时行为；
- 等待/Deadline 与超时结果；
- 取消时如何收敛；
- 丢失、拒绝和资源耗尽如何进入 Node Execution、RunRecord 与指标。

“队列长度 N”本身不是完整交付语义。容量和时长数值由部署与性能证据决定，本候选不得发明统一阈值。

### WF-051　Profile 分类候选

下列分类是[DR-DM-E-001](./decisions/DR-DM-E-001.md)批准的DM-6标准Profile Registry：

| 候选 Profile | 最小语义 |
|---|---|
| Inspection | 有界且不静默丢失；超时或资源耗尽使本次执行明确失败 |
| Preview | 有界、best-effort/latest-wins；允许丢失但必须统计，不影响生产结果 |
| Actuation Result | 内存内有界、带 Deadline 的可靠投递；不得等待磁盘 I/O |
| Result Notification | 有界可靠通知；可以并行持久化重试，但不得阻塞 Actuation |
| Recording Required | 接受与最终提交失败均进入正式 Run/Job 语义 |
| Recording Best Effort | 可以不保留载荷，但必须记录 incomplete/not-retained |
| Telemetry | 可以聚合/采样，必须保留计数和时间窗语义 |

**前向依赖 `FD-WF051-DM6` 已关闭**：DM-6按相同七类取值获批，`contracts/workflow/registries.json`与DM-16端口字段一致。后续若修改分类、丢失或背压语义，必须重新生成Registry并审查WF-050、WF-060，不能沿用本批准快照。

### WF-052　生产链路隔离

Preview、Recording、通知或外部消费者不得借助无界队列隐藏容量不足，也不得让 Viewer 未连接、过慢或崩溃反压 Inspection 生产边。资源池和 Lease 的物理机制由 Buffer/SDK/Plugin 规格定义；Workflow 只冻结可观察的交付结果与失败事实。

**依赖候选**：本条依赖 DM-3 ~ DM-6 与 DM-14。

---

## 7. 观察端口

### WF-060　`DataPublicationPort` 候选

DM-16已由[DR-DM-L-001](./decisions/DR-DM-L-001.md)批准：C-WORKFLOW必须提供窄观察端口，但本节仍是待A-102提升和独立批准的机器定义候选：

```text
DataPublication
├── run_id / node_execution_id
├── output_port_id
├── DataRef
├── delivery_profile
└── scoped_acquisition_capability

PublicationAdmission
├── publication_id / subscriber_id
├── delivery_profile_id + version
├── outcome: accepted | rejected
└── rejection_reason? / reservation_reference?

PublicationCompletion（仅accepted后存在）
├── publication_id
├── outcome: committed | incomplete | failed | cancelled
└── diagnostic_ref? / missing_scope?
```

- Workflow 只发布输出已发生的事实和受控获取能力，不依赖 WPF、Viewer、Preview Service、Recording Service、数据库或文件格式；
- Workflow调度线程上的发布动作必须有界、非阻塞，只能向有界观察分发器提交事实/Capability或立即返回拒绝；不得在该线程内联调用订阅者任意工作，也不得执行复制、LOD、压缩、IPC或磁盘I/O；
- `DataPublication` 本身不延长载荷生命周期；只有成功取得受控 Lease/View 或复制到独立 Pool 后才拥有访问权；
- Preview 提交必须非阻塞，失败立即统计并返回；
- Recording 必须区分 required 与 best-effort 的 accepted/rejected 和最终提交结果；
- `DataPublication`、`PublicationAdmission`与`PublicationCompletion`是三个独立的机器消息类型；不得把Admission/Completion塞入自由字符串`runFact.state`，也不得用Workflow Edge结果替代观察/持久化消费者的接收与完成事实；
- 观察者失败不得改变已产生的权威 DataObject 或伪造节点结果。

**依赖状态**：DataRef语义已由DC-13批准；端口存在、职责边界与非阻塞发布不变量已由DM-16批准；`delivery_profile`取值和accepted/rejected语义已由DM-6批准并关闭`FD-WF051-DM6`。Lease/View物理接口仍依赖未来SDK Interface / Plugin ABI；本Gate A范围批准不得外推为IDL/ABI或完整Workflow Contract v1.0批准。

### WF-061　发布与生产状态解耦

Preview 或 Telemetry 订阅不存在、停止、积压或断开时，Inspection Run 必须能继续按自身交付策略执行。Recording Required 的拒绝/失败属于明确的 Run/Job 语义，不等于允许 Recording 回调在调度线程阻塞磁盘 I/O。

---

## 8. 外部副作用

### WF-080　副作用独立建模

Sink 对 PLC、机器人或其他外部系统产生副作用时，必须生成独立的 `ExternalEffectRecord`；不得只从 `run_state=failed`、传输返回码或日志推断是否已经作用于现场。

最小逻辑事实候选包括：effect、Run/Node Execution、Sink/目标、可选幂等键、载荷摘要、Deadline、投递状态、确认层级、证据级别和诊断引用。字段编码由下游规格冻结。

### WF-081　投递状态与确认层级

候选投递状态为：

`not_attempted · dispatching · acknowledged · applied_confirmed · failed · unknown`

候选确认层级为：

`none · transport · command_accepted · physical_effect`

`acknowledged` 只能声明实际获得的确认层级。传输成功、命令被目标接受和物理动作完成不得互相冒充。

### WF-082　不确定性、幂等与重试

- 命令已发送但确认丢失、Runtime 在发送窗口崩溃或目标不可查询时，状态必须为 `unknown`；
- 只有目标能力明确支持时，才可以使用 `effect_id`/`idempotency_key` 查询、对账或抑制重复；
- 平台不得对不支持幂等或回查的目标承诺恰好一次；
- `unknown` 不得自动转为成功、失败或触发盲目重发；
- 取消 Run 不得删除已经产生或可能产生的副作用事实。

### WF-083　Actuation 与持久化隔离

默认 Actuation Result 路径必须在内存内有界交付，并受明确 Deadline 约束；不得等待 RunRecord、Recording、Artifact、数据库或 Durable Outbox 的磁盘 I/O。持久化与 Result Notification 可以并行进行。

若产品要求“Required Evidence 先提交再 Actuation”，必须由 Project/Job Policy 显式选择并提供 Deadline 与失败动作；不得由存储实现自行开启。

当副作用处于 `dispatching`、`acknowledged`、`applied_confirmed` 或 `unknown`，而 Required Recording 最终失败时，必须产生 `RequiredEvidenceGapAfterActuation` 正式事件；事件至少关联 Run、effect、Recording Policy 和缺失范围，并交给预先批准的 Project/Job Policy。不得只把 Run 标为普通失败。

**依赖状态**：WF-080 ~ WF-083依赖的DM-6、DM-9、DM-10、DM-15已由DR-DM-E-001批准；Sink确认与查询能力仍依赖未来Plugin Contract；处置映射和对外订阅逻辑分别受已批准的C-PROJECT/C-PROTOCOL Gate A最小范围约束，具体Plugin能力与线编码仍开放。

---

## 9. 执行事实与错误

### WF-090　最小执行事实

Workflow Engine 必须向 RunRecord 边界提供下列可追踪事实，而不直接拥有存储格式：

- Run 身份、Workflow Revision、Project/Recipe Snapshot 与终态；
- 每次 Node Execution 的身份、尝试关系、起止、状态和结构化错误；
- `ExecutionInputSet`、输出 DataRef 与直接 lineage；
- 边的丢弃、拒绝、等待超时、取消和资源耗尽事实；
- External Effect 及其确认/不确定状态；
- Required Evidence Gap 等正式事件。

Run 终态、Recording 完整性和 External Effect 状态是正交事实，不得折叠成一个枚举。

### WF-091　结构化错误边界

Workflow 错误至少必须可表达稳定错误码、分类、严重性、来源节点/端口、是否可恢复、关联 Run/Node Execution 和诊断引用。跨 Platform Protocol 的字段和编码由 C-PROTOCOL 定义；本候选不复制 Protocol Error Model，也不得把原生异常文本当作公共错误契约。

**待定 `WF-OD-05`**：共享 Error Model 的单一权威写者及 Workflow 专用错误码表须在 A-102/A-104 协同评审中确定；两份契约不得各自发明冲突枚举。

---

## 10. 最小 Conformance 场景

以下场景定义 A-102 必须建立的测试靶子；具体 API、测试框架、硬件和数值预算不在本候选指定。

| ID | 场景 | 最小可判定结果 |
|---|---|---|
| WF-CF-01 | 创建包含回边的 Inspection Pipeline | 校验失败并给出结构化 cycle 诊断；不得进入 Ready |
| WF-CF-02 | 必需端口未连接或类型不兼容 | 校验失败；不得猜测默认输入或隐式转换 |
| WF-CF-03 | Replay → Mock Process → Sink 正常运行 | 形成唯一 Run、Node Execution、实际输入/输出 DataRef、lineage 和终态事实 |
| WF-CF-04 | 两个不同 stream 的相同 sequence_id 到达多输入节点 | 不得仅按 sequence_id 配对；结果遵循显式选择策略并进入 ExecutionInputSet |
| WF-CF-05 | 多输入缺失、迟到和等待超时 | 每种决定可区分、可追踪；不得用空 DataRef 掩盖 |
| WF-CF-06 | Running时请求取消，观察Cancelled后Reset并再次启动 | 取消事实收敛、未启动节点不再启动、副作用事实保留；未显式Reset不得回Ready，再次启动必须使用新run_id |
| WF-CF-07 | 节点 Deadline 到期 | 节点终态保留 TimedOut 原因；取消/终止结果可判定，不冒充普通失败 |
| WF-CF-08 | Inspection 边容量耗尽 | 不静默丢失；按显式策略超时或失败并写入执行事实 |
| WF-CF-09 | Preview off/normal/slow/stopped/disconnected | Preview 可丢失并计数；Production 等待事件不得因此增加，是否等价按预登记基线判定 |
| WF-CF-10 | DataPublication观察者执行阻塞I/O、长计算、锁等待、接受或拒绝提交 | 调度线程不内联调用观察者，只进行有界非阻塞提交；拒绝必须产生PublicationAdmission(rejected)，接受必须先产生PublicationAdmission(accepted)并最终产生PublicationCompletion；Preview拒绝不改变生产结果，Required Recording拒绝形成正式失败事实 |
| WF-CF-11 | Sink 发送后确认丢失 | External Effect 为 unknown；不得猜测或盲目重发 |
| WF-CF-12 | Actuation 可能已生效且 Required Recording 失败 | 产生可查询、可订阅的 RequiredEvidenceGapAfterActuation，并引用预先登记的处置策略 |
| WF-CF-13 | 对同一节点进行显式重试 | 每次尝试身份和事实独立；前一次记录不被覆盖 |
| WF-CF-14 | 同一 Replay 在 Windows/Linux 执行 | 状态、错误、lineage 拓扑结构严格等价；数值只按所引用 ComparisonProfile 判定 |

WF-CF-09 的吞吐与延迟等价区间必须在测试前按硬件、构建模式和重复测量噪声登记；本文不指定百分比。WF-CF-14 依赖 DC-14，不能用平台全局隐式浮点容差。

---

## 11. 上游依赖与开放项

### 11.1 依赖状态矩阵

| 本文条款 | 上游来源 | 当前限制/落地动作 |
|---|---|---|
| WF-021、WF-022、WF-030~031、WF-060 | DC-9、DC-10、DC-13（已批准） | A-102绑定v1.0并定义DataRef、时间、lineage与发布结构的机器字段和往返测试 |
| WF-CF-14 | DC-14（已批准） | A-102落地Profile引用与防绕测试；仍不得据此宣称真实算法已完成跨平台等价认证 |
| WF-050~052 | DM-3~DM-6、DM-14 | 不冻结队列实现、容量数值或丢失策略枚举 |
| WF-060~061 | DM-16、DM-6 | 不冻结 DataPublicationPort IDL/ABI；必须保留 FD-WF051-DM6 回看 |
| WF-080~083、WF-090 | DM-6、DM-9、DM-10、DM-15 | 不冻结 External Effect、Evidence Gap 和 RunRecord 编码 |
| WF-080~083 | Plugin、Project/Recipe、Platform Protocol 候选 | 不承诺设备确认能力、处置 Schema 或外部传输形态 |

### 11.2 开放项的Gate A处置

| ID | 开放问题 | Gate A处置 |
|---|---|---|
| WF-OD-01 | Job Orchestration 完整模型 | 后续独立契约；Gate A只冻结Inspection DAG，不阻塞三节点链路 |
| WF-OD-02 | 端口类型表达、基数与转换 | 由Workflow Schema固定`data_type_id`、required/cardinality并禁止隐式转换，Gate A关闭 |
| WF-OD-03 | 多输入选择策略 Schema | 必须引用版本化策略并记录逐输入决定；不设隐式默认值，Gate A关闭 |
| WF-OD-04 | 取消、超时和重试策略 Schema | 冻结事实与策略引用；数值/退避归Project或部署配置，Gate A关闭 |
| WF-OD-05 | Error Model 单一权威源 | Registry归C-PROTOCOL，Workflow只占`qivision.workflow.*`，关闭 |
| WF-OD-06 | Node/Run 状态竞争的优先级 | [状态竞争表](../../contracts/workflow/state-race-table.json)冻结Gate A线性化规则，并固定`Cancelled`终态后须显式Reset才能回`Ready`；不得Waiver |
| WF-OD-07 | DataPublication 的订阅、撤销和确认生命周期 | DM-6 Admission/Completion分别由Workflow Schema的`publicationAdmission`与`publicationCompletion`投影，并与Registry取值一致；线程/Transport不在范围 |
| WF-OD-08 | External Effect 恢复与查询能力映射 | Workflow产生事实、Project引用策略、Protocol投影；插件能力后续冻结 |

开放项不得由 Runtime 实现者以私有默认值“临时解决”后形成既成事实。

---

## 12. A-102 提升条件

以下是`A-102 Minimal Workflow Contract`进入Human批准前的条件；这些条件已经由收口包证据与[DR-WORKFLOW-GATEA-001](./decisions/DR-WORKFLOW-GATEA-001.md)闭合，保留本节作为批准依据与后续回归检查：

1. WF-001 ~ WF-091 均由指定 Contract Editor 保持单一写入所有权，并经过独立 Sol XHigh Reviewer；
2. DC-1 ~ DC-14、DM-1 ~ DM-16 的人类批准结果已经逐项回填，所有依赖条款完成差异检查；
3. `FD-WF051-DM6` 已关闭，DM-6 的 Profile 分类与 DM-16 的 `delivery_profile` 字段一致；
4. WF-OD-02 ~ WF-OD-08 已关闭，或分别登记不阻塞 Gate A 的明确后续归属与 Waiver；WF-OD-06 不得以 Waiver 跳过；
5. Source/Process/Sink、端口、DAG、状态、取消、超时、重试、`ExecutionInputSet` 与 `DataPublicationPort` 均有可定位的机器可读候选和语言无关测试向量；
6. WF-CF-01 ~ WF-CF-14 都具有测试输入、预期事实和失败判定；候选语义样本必须标识候选版本，不能冒充正式 Gate 证据；
7. 与 A-103 的 Workflow Schema、A-104 的 Error/Protocol 面以及后续 Plugin Contract 不存在双重权威定义；
8. Reviewer 结论、未决项、来源文档版本/哈希和 Evidence Pack 均可追踪；Reviewer `PASS` 后仍须由 Human Contract Owner 按 Decision Record 流程批准，才能形成可供生产实现消费的版本快照。

本工作项已形成机器候选、向量和Human Gate A范围Decision Record。该契约入口已满足；A-2xx仍须按各自消费关系满足环境、数据、硬件、MODULE/Work Item和直接依赖。Review Eval G-03不再单独阻塞实现，但须在Gate A退出前关闭。

## 12.1 已批准的Gate A范围

经[DR-WORKFLOW-GATEA-001](./decisions/DR-WORKFLOW-GATEA-001.md)批准的范围为WF-001～WF-091及其在`contracts/workflow/**`中的机器投影，限于Source/Process/Sink、端口/DAG、状态事实、取消/Deadline/重试、ExecutionInputSet、七类Delivery Profile、DataPublicationPort、ExternalEffect/EvidenceGap和最小执行事实。明确排除调度/线程/队列实现、容量与时长数值、Plugin ABI、RunRecord物理格式、Transport和完整Job Orchestration；不等于完整Workflow Contract v1.0。

---

## 13. 条款索引

| 范围 | 条款 |
|---|---|
| 权威与边界 | WF-001 ~ WF-003 |
| 执行模型 | WF-010 ~ WF-012 |
| 节点与端口 | WF-020 ~ WF-022 |
| 多输入 | WF-030 ~ WF-031 |
| 状态/取消/超时/重试 | WF-040 ~ WF-044 |
| 交付与背压 | WF-050 ~ WF-052 |
| 观察端口 | WF-060 ~ WF-061 |
| 外部副作用 | WF-080 ~ WF-083 |
| 执行事实与错误 | WF-090 ~ WF-091 |
| Conformance | WF-CF-01 ~ WF-CF-14 |
| 开放项 | WF-OD-01 ~ WF-OD-08 |

---

## 14. 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 Gate A批准状态同步 | DR-WORKFLOW-GATEA-001限范围批准WF-001～WF-091及机器投影；绑定全部DM批准状态并关闭FD-WF051-DM6；保留实现与完整v1.0排除项 |
| v0.1 Gate A独立审查修订 | 将Publication Admission/Completion投影为独立机器消息并强化WF-CF-10；把Run/Node状态枚举与Registry绑定，拒绝拼写错误状态；不选择线程、队列、IDL或Transport实现 |
| v0.1 A-102候选提升 | 增加Workflow JSON Schema、Registry、状态竞争表和WF-CF-01～14语言无关向量；关闭Gate A所需开放项并登记后续归属；保持未批准 |
| v0.1 DM-L一致性修订 | 收紧WF-060：调度线程发布有界非阻塞且不内联订阅者工作；明确DM-16不提前批准DM-6的Profile分类或accepted/rejected语义 |
| v0.1 | 建立 Gate A 前 Workflow Contract 最小预候选；提供稳定 WF 条款 ID、DC/DM 候选依赖、A-102 提升条件和最小 Conformance 场景；未创建任何批准事实或实现选型 |
