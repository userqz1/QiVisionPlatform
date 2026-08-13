# R-WORKFLOW · Workflow Engine 模块候选 v0.1

| 项目 | 内容 |
|---|---|
| Module ID | `R-WORKFLOW` |
| 名称 | Workflow Engine |
| 状态 | **Proposed；仅模块设计候选，不授权 A-2xx 生产实现** |
| 适用 Gate | Gate A · A-203 Workflow Skeleton |
| 契约快照 | Data Contract v1.0、DM-1～16及C-WORKFLOW Gate A最小范围已批准；本文仍只登记模块消费边界，不冻结完整Workflow v1.0、ABI或IDL |
| 上游架构 | [模块边界与依赖规则](../../architecture/QiVision_模块边界与依赖规则_v0.1.md) |
| 直接契约输入 | [Workflow Contract Minimal Candidate](../../architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md) |
| 直接模块输入 | [R-BASE](../R-BASE/MODULE.md)、[R-BUFFER](../R-BUFFER/MODULE.md) |

> 本文设计的是 Inspection Pipeline 的运行时执行模块，不是 Studio 画布、Job Orchestration、插件宿主、设备管理器、持久化服务或协议服务器。候选中的逻辑端口名称只用于划分责任；生产实现只能消费已批准的Gate A范围，不得把候选或未批准范围固化成公共 C++ API、ABI 或 Wire Schema。

## 1. 目的

R-WORKFLOW 在 Windows/Linux C++ Runtime 内提供一次检测工作流的可验证执行能力：校验并装载不可变 DAG 计划，创建独立 Run，按有界数据边调度 Source/Process/Sink 节点，冻结每次调用的实际输入，传播取消和 Deadline，并发布结构化执行事实与受控数据观察事实。

模块必须长期保持以下性质：

- 调度核心只理解节点、端口、依赖、执行状态和策略引用，不理解相机、PLC、算法库或插件实现；
- 每次 Run 和 Node Execution 都是不可覆盖的事实，终态不能复活；
- 热路径只沿有界边传递受控引用，不经过数据库、全局 DataManager 或 UI；
- Preview、Recording、Protocol 和 RunStore 通过窄端口消费事实，不成为调度器依赖；
- 插件节点和设备节点通过组合根注入的执行端口运行，R-WORKFLOW 不依赖 R-PLUGIN、R-DEVICE 或厂商 SDK；
- 外部副作用、Required Evidence 和 Recording 完整性是正交事实，不被折叠成一个 Run 枚举。

## 2. 非目标

- 不拥有 Job Orchestration 的循环、配方切换、批次恢复、生产策略和长事务；Gate A 只实现 Inspection DAG。
- 不拥有 Project/Recipe 的编辑模型、Revision 持久化、部署包或迁移；只消费已经解析且不可变的执行计划与快照引用。
- 不发现、加载或隔离插件，不调用 QiVision Algorithm C ABI，不包装设备 SDK；这些分别属于 R-PLUGIN、R-ADAPTER 与 R-DEVICE。
- 不拥有 Buffer 分配、共享内存、generation、Storage Domain 或跨进程 Lease；这些属于 R-BUFFER。
- 不拥有 RunRecord、Artifact、Recording、Catalog 或数据库格式；只发布需要被记录的事实。
- 不执行点云 LOD、图像压缩、IPC、网络传输、磁盘 I/O 或 Viewer 渲染。
- 不实现 Platform Protocol、认证、权限、会话或 SDK DTO。
- 不选择线程池库、协程框架、Actor 框架、队列实现、序列化格式或商业组件。
- 不在本文写死队列容量、线程数、Deadline、重试次数、吞吐或时延阈值。
- 不把 DAG 节点角色等同于插件类型或进程边界。

## 3. 公共边界与单一 Owner

以下是候选**逻辑端口**，用于约束依赖方向；机器定义由 A-102 和对应契约工作项产生。

| 逻辑边界 | 方向 | 责任 | 不拥有 |
|---|---|---|---|
| `WorkflowDefinitionPort` | 调用方 → R-WORKFLOW | 接收不可变 Workflow Revision/已解析执行计划并返回结构化校验结果 | Project 文件、Studio 编辑模型、隐式类型转换 |
| `RunControlPort` | 调用方 → R-WORKFLOW | Validate/Prepare/Start/Cancel/Query/Reset 控制语义 | Platform Protocol DTO、认证、Job Policy |
| `NodeExecutionPort` | R-WORKFLOW → 注入实现 | 按冻结的 Node Invocation 调用 Source/Process/Sink，并异步返回完成事实 | 插件装载、设备 Session、算法 ABI、进程监督 |
| `ExecutionFactPort` | R-WORKFLOW → 注入消费者 | 发布 Run、Node Execution、Edge、External Effect 与正式异常事实 | RunRecord Schema、数据库事务、磁盘 I/O |
| `DataPublicationPort` | R-WORKFLOW → 注入观察者 | 按 DM-16 候选发布输出发生事实与受控获取能力 | Preview/Recording 实现、载荷生命周期延长、IPC |
| `RuntimeCapabilityResolver` | R-WORKFLOW → 注入实现 | 在进入 Ready 前查询节点能力、版本和资源是否可满足 | 插件目录实现、设备发现、授权后台 |

边界规则：

1. 这些名称不是已批准接口名；若 A-102 改变名称或拆分，本文按权威契约回看。
2. `NodeExecutionPort`、`ExecutionFactPort`、`DataPublicationPort` 和 Capability Resolver 由 R-HOST 组合；R-WORKFLOW 不反向链接其实现模块。
3. R-PROTOCOL 只能经 `RunControlPort` 的公开适配器提交命令，不能读取调度器私有状态。
4. R-PREVIEW、D-RECORDING、D-RUNSTORE 只能订阅公开事实端口，不能读取边队列、Node 对象或内部锁。
5. `DataPublicationPort` 是否成为长期公共面取决于 DM-16；批准前只能用于隔离 Spike 或候选测试替身。
6. Error Model 的稳定码表由 A-102/A-104 确定单一 Owner；R-WORKFLOW 只拥有 Workflow 专用错误语义，不复制 Protocol Error DTO。

## 4. 依赖

### 4.1 允许

- `C-DATA`：DataRef、时间、lineage、类型和等价语义的批准快照。
- `C-WORKFLOW`：DAG、状态、交付、取消、超时、重试和执行事实的批准快照。
- `R-BASE`：强类型 ID、单调 Clock/Deadline、Cancellation、Status 载体和诊断注入面。
- `R-BUFFER`：公开 Buffer/Lease/View 与资源池接口；不得包含其 private 头。
- 标准库与经 Admission/ADR 批准的平台无关基础依赖。

### 4.2 禁止

- `R-PLUGIN`、`R-DEVICE`、`R-ADAPTER`、具体节点或厂商 SDK；替代方式是注入 `NodeExecutionPort` 与 Capability Resolver。
- `R-PROTOCOL`、O-GATEWAY、Studio/.NET/WPF；替代方式是公开应用端口。
- `R-PREVIEW`、Viewer3D、D-RECORDING、D-RUNSTORE、D-ARTIFACT、数据库和文件系统；替代方式是事实端口。
- QiVision 私有 C++ 类型、`qivision_c`、Python 绑定或算法 DLL。
- 全局 Service Locator、跨模块可变单例、无界事件总线和未登记后台线程。

### 4.3 Project/Recipe 边界

R-WORKFLOW 不直接解析 C-PROJECT 文件。部署/组合层必须把已批准的 Workflow Revision、节点参数快照、策略引用和资源绑定解析为不可变候选执行计划，再交给 `WorkflowDefinitionPort`。R-WORKFLOW保存其身份和必要执行值，但不得把 Project/Recipe 私有 Schema 提升成自己的公共类型。

## 5. 内部职责划分

| 内部分区 | 职责 | 禁止渗入 |
|---|---|---|
| `definition` | 接收不可变定义、版本引用和执行计划候选 | Project 文件解析、Studio 编辑状态 |
| `validation` | DAG、端口、基数、能力、资源和副作用前置校验 | 自动修线、隐式坐标/数值转换 |
| `run-controller` | Run 创建、状态线性化、取消、Deadline 与终态收敛 | Job 循环、持久化事务 |
| `scheduler` | 维护 Ready frontier、依赖满足与有界调度 | 插件加载、I/O、长回调 |
| `edge-runtime` | 有界 Edge、等待/丢失事实、Lease 责任转移 | Buffer allocator、无界缓存 |
| `input-selection` | 形成冻结的 `ExecutionInputSet` | 跨 stream 比较 sequence_id、私有默认策略 |
| `node-dispatch` | 通过注入端口提交调用和接收完成 | 直接调用插件/设备/算法 |
| `publication` | 发布 DataPublication 和执行事实 | 压缩、LOD、IPC、磁盘写入 |
| `diagnostics` | 有界指标、Trace 和故障注入 | 业务事实唯一存储、高基数 Metric label |

内部分区可以在实现中合并为较少 Target，但不得借此打破依赖方向。只有证明需要独立版本、构建、Owner 和测试边界时才拆成新模块。

## 6. 生命周期与状态

### 6.1 Engine 与 Run 分离

Engine Service 的进程生命周期由 R-HOST 管理；Run 是 Engine 内部一次不可变执行实例。一个 Engine 可以按部署策略管理多个互相隔离的 Run，但本文不批准并发 Run 数量或公平算法。

```text
Engine: Constructed -> Starting -> Available -> Draining -> Stopped
                                             \-> Faulted

Run controller: Created -> Ready -> Running -> Completed | Failed | Cancelling
                                               Cancelling -> Cancelled
```

- Engine `Available` 只表示服务可接受控制请求，不表示任何 Workflow Revision 已通过校验。
- Run 的 `Completed/Failed/Cancelled` 是不可变终态。控制器返回 Ready 只能准备新的 `run_id`，不能复活旧 Run。
- Engine `Draining` 后拒绝新 Run，允许在明确 Deadline 内收敛或取消在途 Run；超期后的进程处置归 R-HOST。
- Runtime 崩溃后的 incomplete Run 恢复与持久化归 D-RUNSTORE/R-HOST；新进程不得把旧 Run 对象继续当作活实例。

### 6.2 Prepare 与 Start

进入 Ready 前必须：

1. 冻结 Workflow Revision、Project/Recipe Snapshot 引用与已解析参数；
2. 校验 DAG、端口、基数、类型约束和必需输入；
3. 经 Capability Resolver 验证节点版本、资源和副作用能力；
4. 建立有界 Edge 预算计划，但不创建未授权的全局预留；
5. 产生可定位的校验报告与计划 fingerprint。

运行中编辑工作副本、插件目录变化或 Recipe 修改不得改变已启动 Run；若能力在 Start 前失效，Start 明确失败并保留诊断，不能静默降级到另一个节点实现。

### 6.3 终态竞争

所有 Run/Node 状态变化必须经过单一线性化机制；实现可以使用锁、原子或串行执行器，但公共结果必须满足：

- 同一 Run/Node 只能提交一个终态；迟到完成不得覆盖已提交终态；
- Completion 在线性化点先于 Cancel 时，完成终态保留，Cancel 作为已观察但未改变终态的控制事实；
- Cancel 先被接受后，不再启动可避免的新 Node；已运行 Node 继续按能力收敛；
- Deadline 到期必须保留 `TimedOut` 原因，即使随后通过取消机制终止；
- 外部副作用已经发生或可能发生时，取消/失败不得删除其记录；
- 崩溃、完成、取消、超时的完整优先级表属于 `RWF-OD-06`，A-203 生产实现前必须与 WF-OD-06 一起关闭，不能由调度器私自选择。

## 7. 调度、线程与重入

- Scheduler 只能执行短小的状态推进、Ready 判定和端口提交；不得在调度临界区调用未知插件代码、压缩、IPC、网络或磁盘。
- `NodeExecutionPort` 必须允许异步完成。完成回调先进入 Engine 的受控事件入口，再推进状态；禁止从插件线程递归进入调度器并持有跨模块锁。
- 不得在持有 Engine 全局锁时等待 Node、Buffer、观察者或持久化消费者。
- 每个等待操作必须带明确 Deadline/Cancellation 或为立即 `try_*`；禁止无限等待和忙等。
- 调度顺序只有在 C-WORKFLOW 明确规定时才是契约事实。无依赖节点的墙钟完成顺序不得被误写成跨平台确定性承诺。
- Engine 关闭时先停止接受新 Run，再取消/收敛在途调用，释放 Edge 中全部 Lease，最后关闭注入端口；析构函数不得承担可能无限等待的关闭协议。
- in-process Node 无法被 C++ 安全强杀；超时只改变执行事实并请求取消。需要强隔离/终止时由 R-PLUGIN/R-HOST 处理，R-WORKFLOW不得宣称资源已经释放。

## 8. 数据所有权与有界 Edge

### 8.1 Edge Envelope

内部 Edge 项至少关联逻辑 DataRef、源输出端口、目标输入角色、运行身份和受控访问能力。它不是新的 Data Contract 类型，也不得公开 R-BUFFER 私有句柄布局。

- DataObject 发布后不可变；R-WORKFLOW 不能原地改写输入。
- Edge 持有的访问权必须是可计费的 Owner/ReadLease 等公开能力，不能保存裸指针。
- 项从 Edge 移交 Node 调用时，Lease 责任必须显式转移或复制；取消、丢弃、失败和队列清理都必须释放。
- 输出只有在内容 Seal、Descriptor 校验和 lineage 输入冻结后才可发布。
- 热路径不查数据库、不把载荷放进 RunRecord、不使用全局数据注册表。

### 8.2 有界交付

每条 Edge 必须引用版本化 `delivery_profile` 和容量配置。容量为零、Pool 不足、队列满、等待取消和 Deadline 到期都要产生结构化结果。

- Inspection Edge 不得静默丢失；只能按批准策略有界等待或使本次执行明确失败。
- Preview、Telemetry 和 Recording 不是隐藏在 Inspection DAG 中的旁路无界队列；它们经 DataPublicationPort 消费。
- 队列容量不能代替字节预算；大图像/点云必须同时受 R-BUFFER Pool 预算限制。
- R-WORKFLOW不得跨 Pool 借用、触发全局清缓存或为提高吞吐持有 Production Lease 等待下游 I/O。

### 8.3 Preview/Recording 隔离

DataPublication 提交必须是有界、非阻塞或显式立即拒绝的操作。观察者只收到事实与受控获取能力：

- Preview 获取失败可以丢弃并计数，不能改变 Run 结果；
- 观察者取得 Production 短 Lease 后必须复制/LOD 到独立 Pool 并释放，后续工作不再钉住 Production；
- Recording Required 的 accepted/rejected 与最终提交结果进入正式 Run/Job 事实，但其磁盘 I/O 不在 Scheduler 线程执行；
- Viewer 不连接、慢、挂起、崩溃或 Transport 断开不得增加 Production 等待事件。

## 9. 多输入与确定性

每次多输入 Node 调用必须先冻结 `ExecutionInputSet`，包含实际 DataRef、输入角色、选择策略版本、参考时间、同步质量和缺失/迟到决定。

- 不同 stream 的 `sequence_id` 不得直接比较或按相等值配对；
- 选择只依据兼容时钟域、触发事实或已批准策略；不能伪造共同时间；
- wait/drop/fail/use-latest 必须是显式策略结果，不能由队列实现暗中决定；
- 候选等待集合和迟到数据必须有界，清理时释放全部 Lease；
- 输出 lineage 引用本次实际输入集合，而不是仅引用静态上游端口；
- Replay 的结构等价严格判定；数值只引用版本化 ComparisonProfile，不设置平台全局隐式容差。

## 10. 节点调用、重试与外部副作用

### 10.1 Node Invocation

Node Invocation 必须绑定 Run、Node Execution/attempt、不可变参数快照、冻结输入集合、Deadline/Cancellation 和声明能力。实现端返回输出、结构化状态、诊断以及可选 External Effect 事实；原生异常不得穿越端口。

### 10.2 重试

- DAG 不自动重试；所有重试引用显式、版本化策略。
- 每次 attempt 有独立身份，不覆盖前次输入、结果或错误。
- 非幂等 Sink 在 `unknown` 状态不得盲目重发。
- 重试次数、退避和可重试错误集属于 Project/Workflow/Plugin 契约，不由线程池默认值决定。

### 10.3 外部副作用

- Sink 调用必须产生独立 External Effect 事实，区分投递状态和确认层级。
- Actuation Result 走内存内有界 Deadline 路径，不等待 RunStore、Recording、Artifact 或 Outbox 磁盘 I/O。
- `dispatching/acknowledged/applied_confirmed/unknown` 与 Required Recording 失败组合必须产生 `RequiredEvidenceGapAfterActuation`；不能只写 `run_state=failed`。
- 处置策略由 Project/Job Policy 决定；R-WORKFLOW只发布事实并执行已批准策略引用允许的控制结果。
- persist-before-actuate 只能由明确批准的策略开启，并带 Deadline 与失败动作。

## 11. 执行事实、错误与诊断

### 11.1 必须发布的事实

- Run 身份、Revision/Snapshot 引用、起止和终态；
- Node Execution/attempt 身份、输入集合、输出 DataRef、状态和错误；
- Edge wait/drop/reject/timeout/cancel/resource-exhausted 事实；
- External Effect 的投递、确认、不确定与查询结果；
- Recording accepted/rejected/finalization 和 Required Evidence Gap；
- 计划 fingerprint、Capability 校验结果和策略版本引用。

Run 终态、Recording 完整性与 External Effect 状态保持正交。ExecutionFactPort 交付失败不得被日志替代或伪装成成功；其有界可靠语义和 Finalization 关系由 A-102/DM 批准范围冻结。

### 11.2 错误分类候选

模块至少需要表达 validation、capability unavailable、invalid state、deadline、cancelled、edge capacity、buffer unavailable、node failure、observer rejected、effect unknown 与 internal invariant。本文不分配稳定数值码；A-102/A-104 必须确定共享 Error Model Owner。

### 11.3 指标与 Trace

至少记录：

- 每 Run/节点状态计数与时长分布；
- Ready frontier、在途 Node、Edge 项数/字节、wait/drop/reject/timeout；
- 取消请求到收敛、迟到完成、重复/非法回调；
- DataPublication accepted/rejected 与观察者类别；
- External Effect 各状态、unknown 和 Evidence Gap；
- Scheduler step、Node dispatch、事实发布开销与线程饥饿；
- Lease 持有与释放归因，但高基数 ID 只进入受控 Trace/诊断，不作为无限 Metric Label。

正式 Run/Effect 事实不得只存在日志或 Metric 中。

## 12. 性能与资源

Gate A 不预先写死阈值。A-203/A-302 必须在登记硬件、构建模式和重复测量方法上建立：

| 范围 | 待测证据 |
|---|---|
| 空链路开销 | Replay → Mock → Sink 的 Scheduler、Edge、事实发布开销与控制往返 |
| 有界性 | Edge/Ready/完成事件队列峰值，Pool 字节/对象预算，过载后的确定性失败 |
| 取消收敛 | 无阻塞 Node、协作 Node、挂起隔离 Node 三类场景 |
| Preview 隔离 | off/normal/slow/stopped/disconnected 五组 Production 吞吐与等待对照 |
| Recording 隔离 | Required/Best-effort 接受、拒绝、慢磁盘与失败，不让磁盘进入 Actuation Deadline |
| 动态数据 | 2D 4096×3000及300万/500万点云在1/5/10/30 Hz时的边、Lease和复制行为 |
| 稳态 | 30分钟运行的内存、线程、句柄、Edge、Lease 与事实积压趋势 |
| 跨平台 | Windows/Linux结构事实严格等价；数值按 ComparisonProfile |

性能优化不得以无界缓存、丢失事实、绕过 R-BUFFER Lease、改变 Data Contract 或把观察工作移入 Scheduler 为代价。

## 13. 构建与 Conformance

### 13.1 候选目标

```text
qivision_runtime_workflow_core
qivision_runtime_workflow_contract_tests
qivision_runtime_workflow_integration_tests
qivision_runtime_workflow_fault_tests
qivision_runtime_workflow_benchmarks
```

根 CMake 依赖只由 Integrator 在适用契约批准后加入。本文不授权创建产品 Target。

### 13.2 最小场景

| ID | 场景 | 必须结果 |
|---|---|---|
| RWF-CF-01 | DAG 有环、缺必需端口或类型不兼容 | Prepare 失败并给结构化诊断，不进入 Ready |
| RWF-CF-02 | 编辑工作副本在 Run 启动后改变 | 当前 Run 仍使用原 Revision/Snapshot，新 Run 才可使用新版本 |
| RWF-CF-03 | Replay → Mock → Sink | 唯一 Run/Node Execution、实际输入/输出、lineage 与终态事实完整 |
| RWF-CF-04 | 不同 stream 使用相同 sequence_id | 不按 sequence_id 直接配对，ExecutionInputSet 可追踪 |
| RWF-CF-05 | 多输入缺失/迟到/等待超时 | 策略结果明确且候选缓存有界，所有 Lease 最终释放 |
| RWF-CF-06 | Running 时 Cancel | 不启动可避免节点；在途节点收敛；副作用事实保留 |
| RWF-CF-07 | Node Deadline 与完成并发 | 单一终态；TimedOut 因果保留；迟到完成不覆盖 |
| RWF-CF-08 | Inspection Edge/Production Pool 满 | 不静默丢失、不借其他 Pool；有界失败/等待事实完整 |
| RWF-CF-09 | Preview 五组状态 | Production 吞吐/等待在预登记等价区间，Preview 丢失可计数 |
| RWF-CF-10 | DataPublication 观察者阻塞或抛错 | Scheduler 不执行阻塞 I/O；生产结果不被 Preview 改变 |
| RWF-CF-11 | Recording Required 接受后最终失败 | 产生正式 Recording/Run 事实，不在 Scheduler 等磁盘 |
| RWF-CF-12 | Sink 发送后确认丢失 | External Effect 为 unknown，不猜测、不盲目重发 |
| RWF-CF-13 | Actuation 可能已生效且 Required Recording 失败 | 发布 RequiredEvidenceGapAfterActuation 并关联 effect/策略 |
| RWF-CF-14 | 显式重试 | 每次 attempt 独立，旧事实不覆盖，非幂等 unknown 不重发 |
| RWF-CF-15 | Run 完成/失败后 Reset 并再次 Start | 新 run_id；旧终态与事实不可修改 |
| RWF-CF-16 | 注入 Node 回调重入、重复完成或异常 | 受控入口拒绝非法完成；异常不穿越边界；无死锁 |
| RWF-CF-17 | Engine Draining 时存在在途 Run | 拒绝新 Run，按 Deadline 收敛；超期交 R-HOST，不虚构安全终止 |
| RWF-CF-18 | Windows/Linux 同一 Replay | DAG、状态、错误类别和 lineage 拓扑严格等价；数值按 Profile |

RWF-CF-01～14分别落实 WF-CF-01～14；RWF-CF-15～18补充模块生命周期和端口防御。候选阶段只要求测试设计可执行，真实产品证据属于 A-203 完成条件。

## 14. 兼容与迁移

- Gate A 前内部 C++ 实现可演进，不承诺编译器 ABI；跨模块边界只能消费批准快照。
- Workflow Revision/Plan fingerprint 的算法和机器布局由 C-WORKFLOW/C-PROJECT 共同冻结，本文不自行定义。
- 同 Major 的旧 Workflow/Recipe 是否可装载由契约迁移规则决定；R-WORKFLOW必须先迁移/校验，不能部分解释后运行。
- 新 Node Capability、Delivery Profile 或 Error Code 通过版本化能力加入；未知必需能力失败关闭。
- 运行中的 Run 不热迁移定义；升级必须先 Drain，或由未来获批的恢复协议显式处理。

## 15. 安全与故障隔离

- 所有图定义、端口数量、维度、队列容量和策略输入按不可信数据验证，并设对象数/字节上限。
- Node 实现不能获得 Engine 私有对象、全局 Scheduler、其他 Run 的 Edge 或未授权 Buffer Capability。
- 重复/迟到回调、伪造 Run/Node ID、旧 runtime epoch 和跨会话 Capability 必须拒绝。
- 观察者和诊断 Sink 的异常不能穿透 Scheduler；失败必须可观测。
- in-process 崩溃/越界无法由 Workflow 隔离；不可信插件默认由 R-PLUGIN/R-HOST 进程隔离。
- R-WORKFLOW不执行安全 PLC、急停、伺服闭环或硬实时控制，不承诺恰好一次物理副作用。

## 16. Agent 写集与实现拆分

候选实现可按以下互斥写集拆分，但公共类型、根构建和契约机器定义仍由 Integrator/Contract Editor 独占：

| Work Item | 候选唯一写集 |
|---|---|
| Graph/Validation | `runtime-cpp/workflow-engine/definition/**`、`validation/**`及对应测试 |
| Run Controller | `runtime-cpp/workflow-engine/run/**`、状态竞争测试 |
| Edge/Input Selection | `runtime-cpp/workflow-engine/edge/**`、`input-selection/**`及对应测试 |
| Node Dispatch | `runtime-cpp/workflow-engine/dispatch/**`、端口替身测试 |
| Publication/Facts | `runtime-cpp/workflow-engine/publication/**`、事实端口测试 |
| Integration/Bench | `tests/conformance/workflow/**`、`tests/performance/workflow/**`、Evidence Pack |

任何 Builder 需要修改 C-WORKFLOW、DC/DM、公共 Error Model、DataTypeId、根 CMake 或 R-BUFFER 接口时必须停止并升级，不能在模块实现中顺手修契约。

## 17. 完成定义

### 17.1 模块候选可合入

- [ ] 目的、非目标、逻辑端口、依赖、生命周期、线程、所有权、错误、资源、兼容和安全边界完整；
- [ ] 未形成 R-PLUGIN/R-DEVICE/R-PROTOCOL/持久化反向依赖；
- [ ] RWF-CF-01～18与 WF 条款可追踪，开放项均有 Owner/决定时点；
- [ ] Markdown、链接、围栏、写集和 Evidence Manifest 机械通过；
- [ ] 一次独立 L3 语义审查无未解释 P0/P1；
- [ ] 状态仍为 Proposed，未把候选描述为批准或产品实现完成。

### 17.2 A-203 产品实现完成

- [ ] DC-1～14、DM-1～16和 A-102 Gate A 范围具有 Human Decision Record 与可恢复快照；
- [ ] RWF-OD-01～10在实现所需范围关闭；WF-OD-06不得 Waive；
- [ ] 机器定义、Error Model、端口 Owner 和生成物只有一个权威源；
- [ ] RWF-CF-01～18形成自动化/故障注入证据；
- [ ] Windows/Linux构建、Sanitizer、30分钟稳态与平台开销基线有证据；
- [ ] Preview/Recording/Actuation 隔离验证通过，所有资源和线程可归因；
- [ ] 独立实现 Review 与 Evidence Pack 完成。

模块候选评审不得等待全部实现证据；实现完成也不得用候选 Reviewer PASS 代替。

## 18. 未决问题

| ID | 问题 | 推荐候选 | 决定时点 |
|---|---|---|---|
| RWF-OD-01 | Gate A 执行计划的机器 Owner | C-WORKFLOW拥有语言无关定义；R-WORKFLOW只消费生成/适配后的不可变视图 | A-102机器定义前 |
| RWF-OD-02 | NodeExecutionPort 的公共归属 | 由 C-PLUGIN/Host SPI与C-WORKFLOW调用语义共同约束，R-HOST注入；不得成为R-PLUGIN私有类 | Plugin Contract草案与A-203前 |
| RWF-OD-03 | Edge队列与调度实现 | 先以有界接口和证据选择，不锁死线程池/协程/队列库 | A-203 Spike前 |
| RWF-OD-04 | 多Run并发、公平和资源配额 | Gate A允许部署Profile限制并发；不同Run预算必须可归因，不设平台隐藏默认 | 性能基线后 |
| RWF-OD-05 | 多输入选择策略Schema | C-WORKFLOW拥有ID/版本与结果语义；数值阈值来自Recipe/部署 | A-102关闭WF-OD-03时 |
| RWF-OD-06 | 完成/取消/超时/崩溃竞争表 | 建立确定性状态向量；不得以Waiver跳过 | A-102/A-203前 |
| RWF-OD-07 | DataPublication订阅与撤销生命周期 | DM-16批准后冻结逻辑面；回调不在Scheduler执行，不选传输 | A-102关闭WF-OD-07时 |
| RWF-OD-08 | ExecutionFact交付与Run Finalization | 区分内存事实投递、持久化确认和Actuation Deadline；不让磁盘进入默认控制路径 | DM-E/DM-S与A-203前 |
| RWF-OD-09 | Workflow错误码Owner | A-102/A-104共享Error Model单一源，模块只映射实现错误 | A-102与A-104联审前 |
| RWF-OD-10 | Job Orchestration长期归属 | 独立于Inspection Engine；Gate A不把循环/批次策略塞入R-WORKFLOW DAG | 阶段B Job设计前 |

上述推荐值均未批准。普通 Builder 不得用实现代码把开放项变成既成事实。

## 变更记录

| 版本 | 内容 |
|---|---|
| v0.1候选 | 建立Inspection Workflow Engine职责、六个逻辑端口、Run/Node状态与竞争边界、有界Edge/多输入/观察/副作用隔离、18项Conformance和10项未决问题 |
