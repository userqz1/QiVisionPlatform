# R-DEVICE — Runtime Device Service Module Candidate

| 项目 | 内容 |
|---|---|
| Module ID | `R-DEVICE` |
| 名称 | Runtime Device Service |
| 状态 | **责任边界已由[DR-RDEV-001](../../../decisions/DR-RDEV-001.md)批准；生产实现仍未授权** |
| 适用 Gate | Hardware Profile preparation；首个设备服务 Work Item 前必须批准模块归属 |
| 契约快照 | C-DATA v1.0与C-WORKFLOW/C-PROJECT/C-PROTOCOL Gate A最小范围已批准；C-PLUGIN及Device/I/O Profile仍为未批准候选 |
| 上游架构 | [硬件集成层架构](../../architecture/QiVision_硬件集成层架构_v0.1.md) |
| 下游 Profile | [Device & Industrial I/O Plugin Profile](../../architecture/QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md) |

> [DR-RDEV-001](../../../decisions/DR-RDEV-001.md)只批准`R-DEVICE`作为独立Runtime模块以及本文§1～§4的职责/依赖边界。本文不新增第六项长期契约，不定义 C ABI/IDL/序列化；§5以后仍是待独立语义审查的候选，公开类型与消息只能引用未来获批的五项契约快照。

## 1. 目的

`R-DEVICE` 在 Runtime 内提供跨 Run 的统一设备目录、Binding、Session 仲裁、配置代次、健康与恢复协调，使 Workflow、Studio、DeviceCtl 和第三方插件看到同一组设备事实，而不直接接触任何厂商 SDK 对象。这里的“跨 Run”指同一 Runtime 生命周期内可被多个 Run 复用；它不把连接或 Session 当作断电后可恢复的持久状态。

它解决的是“设备长期状态由谁拥有”，不是“所有硬件如何塞进一个万能接口”。设备差异由 C-PLUGIN 下的版本化 Capability Profile 和 Vendor Adapter 表达。

## 2. 非目标

- 不发现、加载或验证插件包；这是 `R-PLUGIN` 的职责。
- 不包装任一厂商 SDK，不持有厂商私有对象；这是 `R-ADAPTER` / Provider 实现的职责。
- 不调度 DAG、不创建或恢复 Run；这是 `R-WORKFLOW` 与应用服务的职责。
- 不拥有 Project/Recipe/Deployment 持久化；只消费解析后的 Selector、Policy 和部署快照。
- 不管理 Production Buffer 内存；采集数据通过 `R-BUFFER` 的公开入口导入。
- 不承担安全 PLC、急停、伺服闭环、轨迹插补或微秒级硬实时。
- 不把 WPF、Studio ViewModel、厂商类型、具体传输或数据库提升为公共边界。
- 第一阶段不承诺远程网段配置、固件升级、多控制器分布式事务或所有厂商跨平台可用。

## 3. 公共边界

当前仅定义接口角色，不冻结函数签名或物理编码。

| 边界 | 候选类型 | Owner | 权威语义来源 | 消费者 |
|---|---|---|---|---|
| `DeviceCatalogPort` | 进程内窄 API | `R-DEVICE` | C-PLUGIN Device Profile：Provider、Descriptor、Capability | `R-PROTOCOL`设备Handler、Runtime应用服务 |
| `DeviceBindingPort` | 应用端口 | `R-DEVICE`；Selector持久化仍归C-PROJECT | C-PROJECT：Selector、Binding、Deployment Revision | Runtime应用服务、部署验证器 |
| `DeviceSessionPort` | 进程内窄 API | `R-DEVICE` | Device Profile：访问模式、`session_id/session_epoch`、busy | Runtime应用服务、经Host Service注入的Device Source/Control桥接 |
| `DeviceConfigurationPort` | 进程内窄 API | `R-DEVICE` | Device Profile：Schema、validate/apply/verify、generation | Runtime应用服务、设备节点桥接 |
| `DeviceHealthPort` | 查询/事件 API | `R-DEVICE` | Device Profile：状态、健康、恢复、结构化错误 | `R-PROTOCOL`设备Handler、Runtime Host、指标系统 |
| `DeviceOperationPort` | Capability 分派 API | `R-DEVICE` | Device Profile + C-WORKFLOW Deadline/取消 + DM ExternalEffect | 经C-PLUGIN Host Service注入的Device Source/Control桥接 |
| `ProviderHostPort` | 组合根注入接口 | C-PLUGIN定义；`R-PLUGIN`实现 | C-PLUGIN Host API / 隔离 Protocol | `R-DEVICE`只消费接口，不链接`R-PLUGIN`实现 |
| `BufferIngressPort` | Buffer 导入接口 | `R-BUFFER`；Provider使用规则归C-PLUGIN | C-DATA + `R-BUFFER`公共能力 | Provider/Adapter导入；`R-DEVICE`只协调Session与观察发布结果 |

边界规则：

1. `R-DEVICE` 返回平台 Descriptor、Ref、Snapshot 与结构化结果，不返回 `void*`、厂商句柄或可变 Provider 容器。
2. Studio、Operator、Platform SDK 和 `qivision-devicectl` 不直接调用上述进程内端口；它们通过 `R-PROTOCOL` 映射后的 Platform Protocol 服务访问。
3. `R-WORKFLOW` Engine本身只调度通用节点，不直接依赖`R-DEVICE`；Device Source/Control桥接只经C-PLUGIN公开Host Service取得有作用域的`DeviceSessionRef`或Capability Ref，不能包含Runtime私有头或缓存Provider私有对象。
4. `R-PROTOCOL`只依赖R-DEVICE的公开应用端口，不读取其内部Registry/Session对象；DTO、认证与会话仍由C-PROTOCOL/R-PROTOCOL拥有。
5. 设备事件必须带 `provider_id`、`device_instance_id`、`session_epoch` 和时钟质量；其最终字段由获批 Profile/Protocol 拥有。

## 4. 依赖

### 4.1 允许

- `R-BASE`：ID、时钟、取消、Deadline、日志、指标和稳定错误基础。
- `R-BUFFER` 公共入口：采集 Buffer 导入、Production Pool 预算和失效检测。
- `C-DATA`：设备输出的数据、时间、来源和逻辑类型语义。
- `C-PLUGIN` Device/I/O Profile：Provider、Capability、Session、参数、事件和动作语义。
- `C-PROJECT` 只读投影：DeviceSelector、Binding、部署快照和恢复策略。
- `C-WORKFLOW` 只读投影：取消、Deadline、Run关联和ExternalEffect调用上下文。
- 由 `R-HOST` 注入的契约所有接口：`ProviderHostPort`、审计端口和策略端口；不得链接其`R-PLUGIN`或持久化模块实现。

### 4.2 禁止

- 禁止依赖具体厂商 SDK、驱动头、DLL/SO、COM对象或厂商错误枚举；只能经 Provider Adapter。
- 禁止依赖 `R-WORKFLOW` 私有类、节点实例或调度队列；Workflow经公开端口调用本模块。
- 禁止依赖 `R-PROTOCOL` DTO或传输库；Protocol Server向内映射本模块端口。
- 禁止依赖 WPF/.NET、Studio、Operator、Viewer或Web框架。
- 禁止读取 Project/Recipe 私有文件、数据库表、Artifact Store私有布局。
- 禁止直接装载插件二进制；插件信任、装载和隔离生命周期由`R-PLUGIN`负责。
- 禁止让 Device Plugin A 直接依赖 Device Plugin B；组合由Runtime协调。

### 4.3 允许依赖方向

```plantuml
@startuml
' UML 2.0 component diagram
title 4.3 允许依赖方向
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "五项契约候选/快照" as CONTRACTS
component "R-DEVICE" as DEVICE
CONTRACTS --> DEVICE
component "R-BASE" as BASE
BASE --> DEVICE
component "R-BUFFER public ingress" as BUFFER
BUFFER --> DEVICE
component "C-PLUGIN ProviderHostPort" as CPLUGINPORT
CPLUGINPORT --> DEVICE
component "R-HOST 组合根" as HOST
DEVICE --> HOST
component "R-PROTOCOL DTO映射" as PROTOCOL
DEVICE --> PROTOCOL
component "R-PLUGIN 实现" as PLUGIN
CPLUGINPORT --> PLUGIN
PLUGIN --> HOST
component "厂商 SDK" as SDK
component "R-ADAPTER / Provider" as ADAPTER
SDK --> ADAPTER
CPLUGINPORT --> ADAPTER
@enduml
```

图中箭头表示构建依赖的“被依赖者 → 消费者”，不是运行时调用方向。`R-DEVICE`本身不得链接厂商 SDK。

## 5. 内部责任分区

这些是模块内部组件，不自动成为新公共模块：

| 内部组件 | 职责 | 不拥有 |
|---|---|---|
| Provider Registry Projection | 经注入端口接收已验证Provider声明，并关联其实例代次 | 插件扫描、签名验证、插件级Capability目录 |
| Device Registry | 合并发现结果、身份稳定性和可用性 | Project持久化、厂商句柄 |
| Binding Resolver | 将批准的Selector解析为实际设备并形成证据 | 自行修改Selector或猜测歧义设备 |
| Session Coordinator | 仲裁exclusive/shared-read/monitor-only、维护epoch | Provider线程和私有对象 |
| Configuration Coordinator | Schema验证、应用编排、验证与generation发布 | Recipe持久化、伪造原子事务 |
| Health & Recovery Coordinator | suspect/recovering/faulted、策略和熔断 | 自动复活旧Run、无限静默重试 |
| Operation Dispatcher | 按Capability路由有Deadline的操作 | Workflow调度、物理成功猜测 |
| Diagnostic Projection | 形成可公开的稳定诊断快照 | Protocol DTO和UI文本 |

禁止把上述组件逐个拆成服务或跨进程，除非真实的独立扩缩容、故障隔离或版本责任要求通过ADR证明。

## 6. 生命周期与状态

### 6.1 模块生命周期

1. `R-HOST`创建`R-BASE/R-BUFFER/R-PLUGIN`后创建`R-DEVICE`。
2. `R-PLUGIN`完成插件验证和Host准备后，由组合根通过C-PLUGIN定义的`ProviderHostPort`把Provider事实接入`R-DEVICE`；两模块不直接包含对方私有头。
3. `R-DEVICE`开始只读发现，建立Device Registry并发布目录版本。
4. 应用服务提交部署解析与Session请求；`R-DEVICE`仲裁后调用对应Provider。
5. Runtime停止时，先拒绝新Session/Operation，再取消或截止在途操作，停止Capability子状态，排空/失效回调，关闭Session，最后让`R-PLUGIN`卸载Provider。
6. 析构完成前必须没有Provider回调能够访问已释放的R-DEVICE状态。

### 6.2 设备基础状态

```plantuml
@startuml
' UML 2.0 state machine
title 6.2 设备基础状态
hide empty description
skinparam shadowing false
[*] --> Discovered
Discovered --> Opening
Opening --> Ready
Opening --> Faulted
Ready --> Suspect
Ready --> Closing
Suspect --> Recovering
Suspect --> Faulted
Recovering --> Ready: new session_epoch
Recovering --> Faulted
Faulted --> Opening: explicit policy or operator
Closing --> Discovered
@enduml
```

- Streaming、Armed、Moving等是Capability子状态，不进入所有设备共有状态。
- 进入`Suspect`只表示证据不足；超时不能证明回调、映射或外部动作已经终止。
- 每次成功打开或重连必须产生新的`session_epoch`；旧epoch请求、回调、Buffer与事件全部拒绝或隔离并计数。
- 恢复只能为下一Run或仍处于显式有界等待策略的当前Run提供事实，不能复活已终态Run。

### 6.3 Debug与Production差异

| 方面 | Debug Runtime | Production Runtime |
|---|---|---|
| 宿主 | Studio启动的会话子进程 | 服务/守护进程，独立生命周期 |
| Session优先级 | 可允许显式人工调试模式 | Production默认优先，诊断只读且不抢占 |
| 重连策略 | 可由工程师显式触发并观察 | 必须来自部署/Job Policy并有界 |
| 诊断 | 可提供详细原始附件 | 默认最小披露、权限和审计 |
| 公共语义 | 与Production相同 | 与Debug相同 |

宿主不同不得产生第二套设备状态机或参数语义。

## 7. 线程、并发与数据所有权

### 7.1 调用与回调

- `R-DEVICE`不假定Provider回调线程；Provider Manifest/Profile必须声明回调线程、并发、可重入和停止排空保证。
- 进入模块的Provider事件先校验Provider代次、`session_epoch`和对象身份，再投递到有界内部Mailbox；禁止在厂商回调线程执行Workflow、IPC、压缩、磁盘I/O或用户回调。
- 对同一Session的状态转换和配置发布必须线性化；不同设备可以并行，但共享Provider/总线限制必须由Capability声明。
- 取消是停止等待/请求终止的协议，不自动撤销可能已经外溢的动作。
- 回调在Session关闭后到达时，必须作为stale事件丢弃并增加诊断计数，不能访问已释放状态。

### 7.2 目录与Snapshot

- Device Descriptor、Capability Snapshot和Configuration Snapshot发布后逻辑不可变；变化生成新revision/generation。
- 查询返回Snapshot或受控View，不返回由Provider持续修改的集合。
- `device_instance_id`与Session身份分离；发现顺序、IP或显示名变化不能静默变成另一物理设备。
- 歧义Selector必须阻止自动Binding，除非Project规则和人工证据明确允许降级匹配。

### 7.3 采集Buffer

```text
Vendor callback
  → Provider/Adapter validates session_epoch
  → bounded Provider ingress or safe copy/ownership transfer
  → R-BUFFER Production Pool
  → DataObject publication to Workflow
```

- `R-DEVICE`协调采集Session和统计，不拥有厂商Buffer，也不绕过`R-BUFFER`建立第二个Production Pool。
- 厂商Buffer有效期短于平台Lease时，Adapter必须在有效期内复制；零拷贝必须证明所有权转移、释放和设备重连安全。
- 队列满策略必须由Acquisition Capability声明为阻塞设备、丢弃最旧/最新、停止采集或Fault之一，并产生指标/事件。
- 隔离Provider默认经Plugin/Ingress Staging传输，不跨进程持有Production Lease。
- Preview、Recording和隔离插件慢/停/断开不得钉住采集回调或Production Pool。

### 7.4 数据边Profile与背压

| 数据边 | Profile | 有界策略 | R-DEVICE责任 |
|---|---|---|---|
| 设备帧/测量输入 | Inspection | 由Acquisition Capability声明；满载不可静默 | 协调Session、暴露水位/丢弃/停止事实；Buffer预算归R-BUFFER |
| 设备状态/健康事件 | Telemetry | 合并重复状态或丢弃非关键样本；关键状态转换不可静默丢失 | 发布不可变Snapshot/Event并提供断点后的当前状态重读 |
| 动作结果 | Actuation Result | 内存内有界可靠、受Deadline约束 | 记录已证明确认层级；满载/超时不得伪造success |
| 诊断通知 | Result Notification | 有界；消费者断开后允许丢弃瞬时通知 | 权威状态仍可由Health/Catalog端口重读 |
| Preview派生 | Preview | R-PREVIEW独立预算、可丢弃 | 只发布可观察源事实，不持有Preview消费租约 |
| Recording | Recording | 由D-RECORDING Staging和最终化策略拥有 | 不在Provider回调或动作Deadline路径等待磁盘 |

设备服务不新建通用Data Bus，也不为上述Profile重定义DM-6；这里只把设备边映射到既有数据管理语义，最终枚举必须回看已批准DM-E。

### 7.5 跨进程Lease与隔离

- 默认跨进程Provider使用独立Plugin Staging/会话导出区；Production Buffer不直接借给隔离Host。
- 若未来专项认证跨进程零拷贝，Holder至少带`provider_host_instance_id/session_epoch/lease_id/deadline`，并有进程存活检测、映射关闭确认和资源上限。
- 心跳或Deadline超期只进入suspect/quarantined并停止续租，不能单凭超时推进generation或复用仍可能被读取的内存。
- 只有确认持有进程死亡或被终止、所有映射关闭且平台所有权恢复后才能安全回收；否则保持隔离并升级诊断。

### 7.6 ComparisonProfile与跨语言边界

- 设备描述符、ID、状态、错误分类、`session_epoch`和配置generation做结构严格等价；不得用浮点容差掩盖字段或状态差异。
- 图像、点云、标定值、同步误差和测量输出的数值比较引用产生该数据的节点/Capability所声明的版本化ComparisonProfile；R-DEVICE不定义全局容差。
- 无序点集、四元数与统计比较沿用DC-14规则；没有ComparisonProfile时只能登记`NOT_VERIFIED`，不能临时猜阈值。
- 跨进程/跨语言只传契约定义的ID、Ref、Snapshot和消息；厂商指针、异常、C++ STL容器和线程对象不得跨边界。

### 7.7 ExternalEffect

- Digital Output、PLC写、机器人和Motion命令必须携带`effect_id`、Deadline和请求确认层级。
- 发送成功只证明相应层级；无回查/幂等能力时确认丢失必须返回`unknown`，不得自动重发。
- Actuation结果走内存内有界路径，不等待RunStore、Recording或Artifact磁盘I/O。
- `RequiredEvidenceGapAfterActuation`由运行/持久化语义拥有；R-DEVICE只输出真实ExternalEffectObservation，不自行决定停线或继续生产。

## 8. 错误、恢复与诊断

### 8.1 稳定分类

模块必须保留Profile规定的稳定分类能力，包括：Provider/驱动不可用、权限、未发现、busy、身份不符、Capability变化、配置非法/部分应用、打开/操作超时、断线、载荷不完整、Buffer寿命违规、外部效果unknown、插件故障和资源耗尽。

具体编号、语言映射和序列化由C-PLUGIN/C-PROTOCOL拥有；R-DEVICE不得以单一`device_error`或厂商字符串替代。

### 8.2 可重试规则

| 类别 | 默认行为 |
|---|---|
| `device_busy` | 返回owner kind与可重试提示；不抢占Production |
| `driver_missing_or_incompatible` | 不自动重试；部署/启动前失败 |
| `device_disconnected` | 进入Suspect/Recovering；按批准Policy有界处理 |
| `configuration_partial/unknown` | 禁止发布成功generation；要求恢复、重开或人工处置 |
| `operation_timeout` | 不推断ExternalEffect未发生；按Capability回查或unknown |
| `plugin_faulted` | 按隔离等级失败/重启Host；新Provider代次后重新发现和Binding |
| `resource_exhausted` | 触发有界降级或Fault；不得扩为无界队列 |

自动恢复的次数、退避与总Deadline属于Project/Job Policy，不在本模块写死数值。

### 8.3 日志、指标与Trace

最小可观测面：

- 目录revision、Provider/设备数、发现延迟和失败分类；
- Session打开/关闭/重连次数、当前epoch、busy与持有者类别；
- 配置generation、应用耗时、partial/unknown计数；
- Stream帧率、Ingress队列水位、丢帧/重复/乱序/不完整载荷；
- Trigger关联质量、时钟/同步质量和失锁事件；
- Operation Deadline、取消、ack层级、unknown与回查结果；
- stale epoch回调、停止后回调和隔离Host崩溃；
- Provider/插件/驱动/固件的已批准诊断投影。

Trace关联至少包含`provider_id/device_instance_id/session_epoch/operation_id`；若属于Run或ExternalEffect，增加`run_id/effect_id`。日志不得输出密钥、敏感参数、用户身份或无必要的设备秘密。

### 8.4 故障注入点

- 发现失败、身份重排、Capability变化；
- 打开慢/超时、Session争用；
- 参数验证失败、部分应用和验证不一致；
- 慢回调、重复/乱序/停止后回调；
- 队列满、Buffer提前回收、隔离Host崩溃/挂起；
- 设备断线、重连换epoch、同步失锁；
- 命令发送后确认丢失、Deadline外溢和回查失败。

## 9. 性能与资源

本文不编造硬件无关阈值。基线必须绑定P-004环境`registry_id/machine_id`、Provider版本、驱动/固件、数据Manifest、构建模式和重复测量方法。

| 指标 | 预算/基线 | 隔离维度 | Gate |
|---|---|---|---|
| 发现延迟与目录发布耗时 | 待目标环境测量 | Provider/网段 | 首个Provider Spike |
| Session打开/关闭/重连耗时 | 待测 | Provider/设备 | 首个真实Adapter前 |
| 配置应用/验证耗时 | 待测 | 参数集/生效条件 | Adapter Conformance |
| 采集回调→Production发布延迟 | 待测P50/P95/P99 | copy/transfer、进程内/隔离 | Gate A/B |
| Ingress队列容量与丢帧行为 | 由Profile声明，测试证明 | Stream/Provider | HW-CF-08 |
| CPU/内存/句柄/线程 | 待长稳测试 | Provider/Session | 认证门 |
| Preview on/off/slow/stopped/disconnected吞吐差异 | 预登记等价区间 | Preview隔离 | HW-CF-09 |
| ExternalEffect command→observation延迟 | 待测并受Deadline约束 | Capability/ack层级 | I/O参考Adapter |

资源预算至少分开：Provider Ingress/Plugin Staging、Production Buffer、诊断事件Mailbox；任何池满都必须有确定策略和指标。

## 10. 构建与测试

候选目标名称不构成最终CMake承诺，但职责必须分离：

```text
Build target:             qivision_runtime_device
Unit test target:         qivision_runtime_device_tests
Conformance target:       qivision_device_profile_conformance
Reference providers:      replay_acquisition_provider
                          mock_digital_io_provider
                          fault_injection_provider
Static analysis:          platform C++ baseline
Sanitizer/platform:       Windows x64 + Linux x64; ASan/UBSan where toolchain supports
```

### 10.1 单元测试集合

- Device Registry去重、身份稳定性、目录revision；
- Selector唯一/无匹配/多匹配与Binding证据；
- Session访问模式、并发争用和停止顺序；
- epoch失效、stale callback和对象释放；
- 配置validate/apply/verify、partial/unknown；
- 状态转换、熔断和有界恢复；
- 结构化错误与敏感诊断过滤。

### 10.2 最小Conformance追踪矩阵

| Profile场景 | 首个执行路径 | R-DEVICE必须提供的可观察事实 |
|---|---|---|
| HW-CF-01 只读发现 | Replay Acquisition | 目录revision变化；发现期间无写操作或External Effect |
| HW-CF-02 身份重排 | Replay Acquisition | 枚举顺序/IP变化后仍解析到相同稳定身份；降级依据可见 |
| HW-CF-03 Session争用 | Mock Digital I/O + 并发诊断客户端 | Production访问模式、冲突方和拒绝原因可见；诊断不隐式抢占 |
| HW-CF-04 重连代次 | Replay Acquisition + Fault Injection | 新旧`session_epoch`可判定；旧请求、回调和帧被拒绝并计数 |
| HW-CF-05 参数原子成功 | Mock Parameter Provider | validate/apply/verify成功后才推进configuration generation |
| HW-CF-06 参数部分失败 | Fault Injection | partial/unknown逐项结果、恢复要求和未推进的代次可见 |
| HW-CF-07 Buffer寿命 | Replay Acquisition + R-BUFFER | 导入后数据遵守平台Lease/generation；厂商回收后不可读取旧载荷 |
| HW-CF-08 队列满 | Replay Acquisition + Fault Injection | 实际overload策略、丢弃/阻塞计数和结构化事件可见 |
| HW-CF-09 Preview慢/停/断 | Replay Acquisition + Preview对照装置 | Preview状态变化不改变Production Pool等待与预登记吞吐等价结论 |
| HW-CF-10 触发关联 | Replay Acquisition | exact/inferred/unavailable、触发关联ID与时间质量保持事实语义 |
| HW-CF-11 多设备失锁 | 两个Replay Provider + 同步故障注入 | 同步质量降级、受影响Session和恢复边界可见 |
| HW-CF-12 发送后确认丢失 | Mock Digital I/O | effect为`unknown`且没有未声明的自动重发；回查能力声明可见 |
| HW-CF-13 Deadline外溢 | Mock Digital I/O + 延迟确认 | 超时与最终External Effect Observation分别记录，不伪造“未发生” |
| HW-CF-14 Actuation后录制失败 | Mock Digital I/O + Recording故障注入 | R-DEVICE输出真实动作观察；运行层产生`RequiredEvidenceGapAfterActuation` |
| HW-CF-15 掉电与恢复 | Replay Acquisition + Fault Injection | 当前Run影响、资源释放、新Session/epoch与后续Run边界可见 |
| HW-CF-16 Provider崩溃 | 隔离Fault Injection Provider | Host死亡、隔离等级、Session终态和Runtime存活/失败事实可见 |
| HW-CF-17 跨平台能力缺失 | Windows/Linux Deployment Preflight | 缺失OS/驱动/Capability在启动生产前形成结构化诊断 |
| HW-CF-18 关闭竞态 | Fault Injection迟到回调 | drain完成后回调不能访问已释放状态；stale事件被拒绝并计数 |
| HW-CF-19 敏感诊断 | Replay/Mock/Fault诊断包 | Manifest、日志和诊断导出通过敏感字段过滤检查 |
| HW-CF-20 独立实现者 | 无Runtime源码的独立Builder | 只凭候选公开Profile/SDK完成Mock Provider并通过同一Conformance套件 |

Replay/Mock/Fault Provider分别承担确定性采集、工业I/O与异常注入；首个真实Camera Adapter随后验证厂商生命周期、Driver、Buffer和长稳资源基线。Mock/Replay实现不得访问Runtime私有头，否则HW-CF-20不能成立。此表只追踪测试责任，不把Profile候选提升为已批准契约。

### 10.3 集成测试

```text
Replay Provider → R-DEVICE → Acquire Source Node → Mock Process → Result Sink
Mock I/O Provider → Control Node → ExternalEffectObservation → RunRecord projection
Device disconnect/reconnect → old epoch rejected → new Run uses verified binding/config
Studio/DeviceCtl concurrent read-only diagnosis → one Runtime fact source
```

在C-DATA/DM/C-PLUGIN/Profile批准前，以上只能作为不冻结公共布局的Spike/测试设计，不能成为生产ABI承诺。

## 11. 兼容、升级与迁移

- Provider、Capability与Parameter使用稳定ID和独立版本；同Major只能增加可选能力/字段，不得改变既有含义。
- `session_id/session_epoch`是运行时身份，不跨重启恢复；持久化记录保存其诊断值，但不得重建旧Session。
- DeviceSelector和Binding Record由C-PROJECT拥有；设备替换、身份稳定性降级或Capability变化必须形成新Binding证据。
- Provider升级后必须重新验证Manifest、驱动/固件范围、Capability和Conformance；不能仅凭相同文件名继续运行。
- 旧项目缺少新可选Capability时可以兼容；缺少部署必需Capability时必须在启动Job前失败。
- 厂商错误码可作为诊断附件变化，平台稳定错误分类不能在同Major内重解释。
- 进程内与隔离Host切换不能改变公共Profile语义，但可能改变性能基线和部署资格，必须重新认证。

## 12. 安全与跨平台边界

- 改参、触发、输出、运动、复位和固件相关操作必须通过权限、生产Session冲突检查和审计端口。
- 默认诊断为只读；危险操作不得由“测试连接”隐式触发。
- R-DEVICE的Windows/Linux跨平台承诺只涵盖平台状态与错误语义；厂商Driver/Adapter支持矩阵由插件Manifest声明。
- Linux目标机必须能通过同一Platform Protocol和`qivision-devicectl`诊断，不要求安装Studio。
- Windows-only Provider可以在离线项目中被描述，但部署到Linux必须在启动生产前结构化失败。
- 供应链信任、签名、授权与进程内资格由C-PLUGIN/R-PLUGIN拥有，R-DEVICE只消费已验证结论。

## 13. Agent写集

未来实现任务的默认写集候选：

```yaml
write_set:
  - runtime-cpp/device-service/**
  - tests/unit/runtime-device/**
read_only:
  - contracts/**
  - runtime-cpp/base/**
  - runtime-cpp/buffer/**
  - runtime-cpp/plugin-host/**
protected:
  - contracts/**
  - runtime-cpp/base/**
  - runtime-cpp/buffer/**
  - runtime-cpp/plugin-host/**
  - CMakeLists.txt
  - CMakePresets.json
  - cmake/**
```

公共SDK/Schema/IDL、根构建和Conformance Golden由各自权威工作项拥有，不得由R-DEVICE Builder顺手修改。DR-RDEV-001只批准模块存在和§1～§4边界，本候选写集不构成实现授权。

## 14. 完成定义

- [x] HD-1/HW-OD-01由[DR-RDEV-001](../../../decisions/DR-RDEV-001.md)批准R-DEVICE为独立Runtime模块；批准范围仅含§1～§4。
- [ ] C-PLUGIN基础契约与Device/I/O Profile Gate范围获得批准快照。
- [ ] C-DATA/DM/C-WORKFLOW/C-PROJECT/C-PROTOCOL依赖条款已回看并绑定版本。
- [ ] DeviceCatalog/Binding/Session/Configuration/Health/Operation边界有机器定义和Conformance向量。
- [ ] Replay、Mock I/O、Fault Provider在不访问Runtime私有头的情况下通过规定场景。
- [ ] 错误、取消、Deadline、Session争用、配置partial/unknown、关闭竞态可重复测试。
- [ ] 慢消费、队列满、断线、重连、Provider崩溃/挂起和stale epoch无虚假成功或脏数据。
- [ ] ExternalEffect确认丢失与unknown不被猜测或盲目重发；Actuation不等待磁盘。
- [ ] Windows/Linux目标构建与诊断行为有证据；厂商能力差异保持显式。
- [ ] 性能/长稳基线绑定已登记环境、Provider和数据Manifest。
- [ ] 依赖审计证明R-DEVICE未链接厂商SDK、WPF、`R-PLUGIN`实现、Protocol DTO或Workflow私有实现。
- [ ] 独立Reviewer无P0/P1 BLOCK；Reviewer PASS不替代Human批准。

## 15. 未决问题

| ID | 问题 | 推荐候选 | 决定时点 |
|---|---|---|---|
| RDEV-OD-01 | 是否批准R-DEVICE为独立Runtime模块及本文§1～§4责任/依赖边界 | **已批准：[DR-RDEV-001](../../../decisions/DR-RDEV-001.md)**；不自动批准后续实现取向 | 已关闭 |
| RDEV-OD-02 | DeviceCatalog/Session窄API属于C-PLUGIN Host API还是内部应用端口Schema | 语义归C-PLUGIN Profile；进程内端口归模块，跨进程投影归Protocol | 机器定义前 |
| RDEV-OD-03 | DeviceSelector降级匹配规则 | 默认稳定ID；任何降级需C-PROJECT规则和人工证据 | A-103设备绑定条款前 |
| RDEV-OD-04 | Provider Ingress和Production Pool之间的零拷贝资格 | 默认安全复制；按Adapter专项认证开放 | 首个高吞吐Adapter前 |
| RDEV-OD-05 | 自动重连Policy的最小策略集合 | 有界、可审计；具体枚举归Project/Job Policy | 首个生产Runtime前 |
| RDEV-OD-06 | 远程网段发现/配置进入哪个产品阶段 | 首版仅目标Runtime本地发现 | Gate C规划前 |

`RDEV-OD-01`与`RDEV-OD-02～06`已经分开处理。[DR-RDEV-001](../../../decisions/DR-RDEV-001.md)批准独立模块与职责边界，但没有批准端口Schema归属、Selector降级、零拷贝、重连策略或产品阶段。后五项改变公共边界、现场行为或性能/产品取向，必须由对应Owner逐条处理；普通实现算法、容器和线程池选择不进入此表。

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1候选 | 将硬件集成专题中的R-DEVICE候选落成模块级责任、端口角色、依赖、生命周期、并发/Buffer、ExternalEffect、诊断、资源、Conformance、兼容和开放项；未冻结ABI/IDL |
| DR-RDEV-001索引 | 人类批准R-DEVICE为独立Runtime模块及§1～§4职责/依赖边界；RDEV-OD-02～06、§5以后语义和生产实现仍未批准 |
