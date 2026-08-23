# R-BASE — Runtime Base Module Candidate

| 项目 | 内容 |
|---|---|
| Module ID | `R-BASE` |
| 名称 | Runtime Base |
| 状态 | **Proposed；模块已存在于总体边界，本文详细设计尚未批准且不授权生产实现** |
| 适用 Gate | Gate A Runtime骨架前 |
| 契约快照 | Data Contract v1.0及C-WORKFLOW/C-PROTOCOL Gate A最小范围已批准；R-BASE仍不得拥有或复制其业务字段、枚举与Wire语义 |
| 上游架构 | [模块边界与依赖规则](../../architecture/QiVision_模块边界与依赖规则_v0.1.md) |

> R-BASE是Runtime依赖图的稳定叶子，不是第六项长期契约，也不是`common/utils`目录。它提供跨模块复用的基础机制和注入端口，但不拥有业务状态、业务错误码、协议编码、数据契约或策略。

## 1. 目的

R-BASE为Windows/Linux C++ Runtime模块提供一致、可测试且不依赖业务模块的基础机制：强类型身份载体、本地单调时间与Deadline、协作取消、结构化Status载体、诊断上下文，以及日志/指标/Trace的窄注入面。

它的价值不是减少几行重复代码，而是让以下基础事实在所有Runtime模块中保持一致：

- 时间间隔不受UTC回拨影响；
- Deadline与取消是不同事实；
- 原生异常和文本日志不成为机器错误契约；
- 相关ID不会因使用裸字符串而互换；
- 日志/指标后端可以替换，正式业务事实不依赖日志保存；
- 单元测试可以注入可控时钟、取消和诊断Sink。

## 2. 非目标与准入规则

### 2.1 明确非目标

- 不定义DataHeader、DataTypeId、坐标、单位、来源或数值比较；这些属于C-DATA。
- 不定义Run/Node状态、重试、边背压、ExternalEffect或业务Deadline策略；这些属于C-WORKFLOW、DM和Project/Job Policy。
- 不定义Platform Protocol Error DTO、错误码表、命令、事件、认证或Trace传播编码；这些属于C-PROTOCOL。
- 不定义Plugin ABI、Algorithm C ABI或跨语言对象布局。
- 不实现Buffer Pool、共享内存、Arena或Production/Preview/Recording/Plugin Staging资源池；这些属于R-BUFFER或相应数据模块。
- 不提供线程池、任务调度器、Actor、事件总线、Service Locator或依赖注入容器。
- 不提供文件系统、数据库、JSON/YAML、网络、IPC、动态库装载、压缩、图像/点云数学或厂商SDK包装。
- 不选择日志、指标、Tracing或崩溃收集的商业/开源后端。
- 不建立万能异常基类层次，不把异常作为正常跨模块控制流。
- 不把便利函数、字符串处理、容器别名、宏集合或第三方库re-export塞入`common/utils`。

### 2.2 新能力准入测试

任何新增或扩展的公共/内部能力、依赖、后台设施、第三方库、公共头导出或进程级状态都必须创建一份[《R-BASE Admission Record》](./RBASE_ADMISSION_RECORD_TEMPLATE.md)，并逐项通过以下稳定规则：

| ID | 必须证明 | 最低证据 |
|---|---|---|
| `RB-ADM-01` | 至少两个独立Runtime模块具有相同**语义**需求，而不是仅仅代码相似 | 两个消费模块、各自不同用例、候选API/行为及为何不能保持局部的说明 |
| `RB-ADM-02` | 不依赖设备、算法、Workflow、Protocol、Project、Studio、持久化或其他业务类型 | include/import/link/type-source清单与依赖图；业务DTO/Schema扫描结果 |
| `RB-ADM-03` | 能以平台无关测试证明Windows/Linux语义一致 | 测试向量、两平台结果、工具链/构建Profile；不支持项必须明确失败 |
| `RB-ADM-04` | 失败、取消、Deadline、资源、线程和关闭行为可判定且有界 | 故障/并发/关闭测试，分配、锁、线程、队列与I/O预算说明 |
| `RB-ADM-05` | 不修改或暗中冻结公共ABI/IDL/长期契约，也不re-export第三方布局 | 公共头类型来源、ABI/IDL影响分析与相邻契约Owner确认 |
| `RB-ADM-06` | 找不到更窄且更有语义的Owner | 至少比较“留在每个消费者”“提取到相邻窄模块”“进入R-BASE”三种归属及拒绝理由 |

规则适用于“实现细节”名义下的新队列、线程、缓存、注册表和SDK适配；改名、放入`detail/`或仅私有链接都不会豁免准入。代码重复本身不构成上移理由。

### 2.2.1 首批种子能力不构成准入豁免

§3列出的`StrongId/Clock/Deadline/Cancellation/Status/Diagnostics`等能力是随本MODULE首次提出的**种子候选集合**，不是已经通过`RB-ADM-01～06`的既成能力。Human Architecture Owner批准本MODULE职责边界时，只能批准“R-BASE可以成为这些机制的候选Owner”，不得把该批准解释为生产实现准入、公共接口冻结或对消费者证据的永久豁免。

首批种子能力按以下规则收敛：

1. 在任一能力的首个生产实现或首个消费者接入合并前，必须创建一个或多个`Bootstrap Admission Record`；记录使用普通Admission Record的全部字段、角色和裁决规则，不另造较弱流程。
2. `RB-ADM-01`至少要绑定两个独立消费模块的可定位工作项、候选调用面和不同用例。只有设计期计划、没有真实构建或消费证据时，该项保持`NOT_VERIFIED`，可以支持边界评审与隔离Spike，但不得进入生产实现。
3. R-BUFFER、R-WORKFLOW等消费者出现后，Integrator必须把实际include/link/调用与测试证据回填到对应记录；若最终只有一个消费者或存在更窄Owner，该能力必须留在消费者或重新归类。
4. 种子集合以外的任何新增/扩展仍从第一次提案起执行普通Admission流程；首批种子规则不得被引用为后续豁免先例。

### 2.3 裁决职责与拒绝流程

| 角色 | 职责 | 不得做 |
|---|---|---|
| Proposer/Builder | 填写Admission Record、提供候选API/依赖和全部证据 | 自行宣布准入PASS，或用未登记“实现细节”绕过记录 |
| R-BASE Owner | 检查记录完整性、公共面/依赖/资源边界，并给出ACCEPT/REJECT建议 | 代替相邻Owner定义业务语义 |
| Adjacent Semantic Owner | 确认该能力没有抢占其契约/模块Owner，或明确指出更窄归属 | 因减少本模块代码而把业务语义推入R-BASE |
| Independent Architecture Reviewer | 逐项复验`RB-ADM-*`和负向Conformance，输出PASS/BLOCK | 将工具PASS升级成人类架构批准 |
| Human Architecture Owner | 对进入R-BASE的边界变化作最终批准并留下可追溯记录 | 省略前述证据或把批量文件默认全批 |

裁决规则：

1. 任一`RB-ADM-*`为FAIL/NOT_VERIFIED，结果即`REJECT`，能力留在消费模块；不得以Waiver默认为R-BASE能力。
2. R-BASE Owner与Adjacent Owner有归属争议时停止实现，提交ADR/RFC给Human Architecture Owner；争议未关闭前不得合并。
3. ACCEPT与REJECT都必须保存Admission Record、审查结论、审计提交、证据哈希和supersedes关系；拒绝记录用于防止换名重提绕门。
4. 同一提案的范围、依赖、公共类型、资源模型或Owner实质变化后必须新建记录，不得沿用旧PASS。
5. 公共头、根构建、依赖白名单和准入索引由Integrator独占写入；普通Builder只能提交候选记录与自己的实现写集。

准入记录的权威目录为`docs/modules/R-BASE/admissions/`，普通记录文件名使用`RB-ADMISSION-<NNN>.md`，首批种子记录使用`RB-BOOTSTRAP-ADMISSION-<NNN>.md`；首次真实提案时才创建，不为不存在的能力伪造记录。Integrator维护同目录机器可读索引，至少登记Admission ID、fingerprint、状态、审计提交、记录哈希和supersedes；`REJECTED`记录永久保留。

**首次提案必须原子建立载体。** Integrator必须在接受第一份普通或Bootstrap Admission Record进入语义审查前，创建`admissions/`目录和机器可读索引，并在同一集成变更中登记首条记录。索引缺失、首条记录未登记、fingerprint不可比较或记录与索引哈希不一致时，Architecture Test必须失败关闭；不得先评审/合并记录、以后再补索引。索引的物理编码由治理工作项决定，不改变上述必需字段与失败语义。

执行任务系统指定当次真实角色身份，长期MODULE只定义职责，不记录易过期负责人。

## 3. 公共边界与权威归属

当前只定义候选角色，不冻结C++签名、模板布局、ABI或序列化。

| 候选边界 | R-BASE提供的机制 | 不归R-BASE所有的语义 | 主要消费者 |
|---|---|---|---|
| `StrongId<Tag>` / `OpaqueId` | 类型不可混用的内部身份载体、生成与比较机制 | `run_id/data_id/request_id/effect_id`的字段、作用域、持久化和Wire编码 | 全部Runtime模块 |
| `Clock` / `MonotonicInstant` / `Duration` | 同一Runtime启动周期内的单调时间和可注入测试时钟 | Data事件时间、曝光时刻、设备/PTP质量与跨机器比较 | Workflow、Buffer、Plugin、Device、Protocol应用层 |
| `Deadline` | 由本地单调时钟计算剩余预算/是否到期 | 各业务作用域的时长、继承、策略和超时终态 | Workflow、Protocol、Device、持久化模块 |
| `CancellationSource/Token` | 单向、协作式取消请求和观察机制 | Run/Node最终状态、外部副作用回滚、强制终止策略 | 所有异步Runtime模块 |
| `Status` / `Result<T>` | 无异常的内部成功/失败载体、已批准`ErrorIdentity`与受控诊断引用的机械承载 | 共享Error Model码表、严重性业务含义、重试授权和Protocol DTO | 所有Runtime模块 |
| `DiagnosticContext` | 受控Correlation字段的不可变/作用域传播 | 权限、脱敏、对外披露和业务审计Schema | 日志、指标、Trace适配器及消费模块 |
| `LogSink` | `try_emit`式结构化日志入口、丢失计数接口与空实现 | 队列/Exporter后端、文件、轮转、上传、保留、用户文案 | Runtime Host注入，所有模块消费 |
| `MetricSink` | `try_record`式Counter/Gauge/Histogram入口与空实现 | 导出协议、聚合后端、告警规则和业务KPI | Runtime Host注入，所有模块消费 |
| `TraceSink` / `SpanContext` | `try_record`式本地Trace关联入口 | W3C/OTLP等Wire格式、远程采样和Protocol传播Schema | Runtime Host/Protocol适配器 |

边界规则：

1. 上述接口是Runtime内部API，不自动进入Platform SDK、Plugin SDK、Algorithm SDK或任何C ABI。
2. R-BASE可以承载契约已经批准的值，但不能反向成为该值的规范性权威。
3. `Result<T>`不得跨C ABI/Plugin ABI边界；边界Adapter必须转换为对应契约定义的稳定表示。
4. `Status.message`只供诊断/人读，机器分支只能使用已批准的Domain/Code或明确状态，禁止解析文本。
5. 日志、Metric和Trace是观察面；Run终态、错误、ExternalEffect和Required Evidence Gap必须进入各自权威事实存储，不能只写日志。
6. Required审计/证据不是`LogSink`的一种配置；它必须通过RunRecord、Recording或专用事实端口进入显式Finalization策略。

## 4. 依赖

### 4.1 允许

- C++标准库中已验证跨平台行为的最小子集；
- Windows/Linux平台薄适配，用于单调钟、进程/线程标识和低层诊断；
- 由构建系统注入的编译器/平台Capability宏，但不得泄漏为公共业务语义；
- 经相应契约批准、由单一机器定义生成的纯值叶子（例如`ErrorIdentity`或ID标签），前提是它不反向引入业务Schema、序列化或服务依赖；
- 未来经独立工作项批准的基础实现库，仅能隐藏在私有实现中，不得re-export第三方类型。

### 4.2 禁止

- 禁止依赖任何其他`R-*`、`D-*`、Studio、Operator、Viewer或具体插件模块；
- 禁止依赖五项契约的完整业务Schema、DTO或服务生成物；除4.1所述纯值叶子外，必要映射由消费模块/Adapter完成；
- 禁止依赖WPF/.NET、Qt、厂商SDK、QiVision算法ABI、数据库、网络或序列化框架；
- 禁止把日志后端、Telemetry SDK或Crash SDK类型暴露在R-BASE头文件中；
- 禁止在R-BASE内读取环境变量、配置文件或全局Project/Deployment状态决定业务行为；
- 禁止使用未受控的进程级可变Singleton作为正常依赖入口。

### 4.3 允许依赖方向

```plantuml
@startuml
' UML 2.0 component diagram
title 4.3 允许依赖方向
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "C++标准库最小子集" as STDLIB
component "R-BASE" as BASE
STDLIB --> BASE
component "Windows/Linux薄适配" as PLATFORM
PLATFORM --> BASE
component "R-BUFFER" as BUFFER
BASE --> BUFFER
component "R-WORKFLOW" as WORKFLOW
BASE --> WORKFLOW
component "R-PLUGIN" as PLUGIN
BASE --> PLUGIN
component "R-DEVICE" as DEVICE
BASE --> DEVICE
component "R-PROTOCOL" as PROTOCOL
BASE --> PROTOCOL
component "D-* 持久化模块" as PERSIST
BASE --> PERSIST
component "R-HOST" as HOST
BASE --> HOST
@enduml
```

箭头表示“被依赖者 → 消费者”。任何从R-BASE反向指向业务模块的构建边都属于架构错误。

## 5. 内部责任分区

这些目录/组件是候选实现分区，不自动成为公共模块：

| 分区 | 职责 | 禁止膨胀方向 |
|---|---|---|
| `identity` | 强类型内部ID载体、生成、比较、测试映射 | 不登记全局业务对象，不充当Registry |
| `time` | Monotonic Clock、Duration、Deadline、测试Clock | 不做设备/PTP同步、时区、日历或业务超时配置 |
| `cancellation` | Source/Token、订阅与并发收敛 | 不做线程终止、Run状态机或重试策略 |
| `status` | Status/Result机械载体、异常边界转换辅助 | 不拥有共享错误码表，不做本地化文案 |
| `diagnostics` | Correlation Context、Log/Metric/Trace端口 | 不持久化业务事实，不选择后端 |
| `platform` | 极薄的Windows/Linux低层实现 | 不变成通用OS封装库 |

R-BASE内部组件之间不得形成隐藏Service Locator。需要时由构造参数或Runtime Host明确注入Clock、Sink等依赖。

## 6. 生命周期与状态

R-BASE没有独立服务线程、进程或业务状态机：

1. `R-HOST`最先构造平台Clock、ID Generator和符合本MODULE调用约束的诊断Sink组合；
2. 其他模块通过显式构造参数取得窄接口；
3. Runtime进入停止阶段后，Sink先停止接受新的远程/持久化工作，但仍允许有界排空本地诊断；
4. 所有消费模块销毁后，最后销毁R-BASE组合对象；
5. 析构不得抛异常，也不得等待无界外部I/O。

Debug与Production使用相同Clock/Deadline、取消和Status语义。Debug可以增加已授权诊断字段，Production默认最小披露、限流和审计；Sink故障不得拖垮生产关键路径。宿主形态只能改变Sink和诊断策略，不能产生第二套基础语义。

## 7. 线程、并发与所有权

### 7.1 时间与Deadline

- `MonotonicInstant`只允许与同一`clock_domain_id`的Instant比较；跨Runtime启动周期比较必须失败或由上层显式映射。
- `Duration`与`MonotonicInstant`使用有界整数语义；加减溢出必须可检测，不得静默环绕。
- UTC/Wall Clock只用于人读、审计映射或持久化辅助，不能用于Deadline和间隔判定。
- `Deadline`表示本地等待预算的绝对终点；“没有Deadline”必须显式表达，不能用最大整数、0或负数暗示。
- 子操作可以收紧父Deadline，不能未经策略授权延长父预算。
- 测试Clock推进必须由测试显式驱动，禁止依赖真实sleep证明时序。

### 7.2 取消

- 取消状态单向变化：`not_requested → requested`；不得复位或复用Token承载下一次操作。
- 取消请求必须幂等且线程安全；它表示“请求停止可避免的工作”，不表示工作已终止、资源已释放或副作用未发生。
- Token不拥有线程、任务或资源；消费方仍负责检查、收敛和报告最终结果。
- 回调注册/注销必须定义竞争结果：回调至多执行一次，且注册者能够判定取消已发生；具体API在实现工作项中验证。
- 不允许使用强杀线程、异步异常或销毁仍被回调访问的状态模拟取消。

### 7.3 Status与异常边界

- `Status`发布后逻辑不可变，可廉价复制或移动；诊断附件必须有界。
- `Status`只保存从已批准单一机器定义取得的、不透明`ErrorIdentity`；R-BASE不注册Domain、不分配Code，也不提供第二套“临时全平台枚举”。
- 异常不得穿过线程入口、C ABI、Plugin ABI或进程边界；边界必须捕获并转换为Status或Fatal事实。
- `recoverable`提示不等于重试授权；幂等性、Deadline、状态和Policy仍由上层判定。
- OOM、栈损坏、内存破坏和违反关键不变量不强行伪装成普通Status；由明确Fatal/Crash策略处理。
- 诊断原文、堆栈和本机路径只经受控引用或授权Sink暴露，不成为稳定错误语义。

### 7.4 日志、指标与Trace

- 面向生产调用方的`try_emit/try_record`契约必须`noexcept`、不得等待远程Exporter/磁盘/网络，并返回`accepted/dropped/unavailable`一类机械结果；R-BASE不在该调用后隐藏Exporter I/O。
- R-BASE只定义入口约束、Null/Drop实现和本地丢失计数机制，不拥有Exporter线程、通用队列或后端生命周期。`R-HOST`只能注入通过Conformance验证的实现；任意第三方Sink不能因为“已注入”而获得阻塞调用方的许可。
- Sink不可用时允许丢弃/聚合观察数据并增加独立本地丢失计数；不得因此把业务成功改为失败。Required审计/证据必须走独立事实端口，不能把观察Sink升级为生产Finalization依赖。
- 指标Label必须受Schema和基数预算控制；`run_id/data_id/request_id`默认不得作为长期Metric Label，可进入Trace/日志Correlation。
- Context通过显式作用域传播；不能依赖线程本地状态跨协程、回调或线程池自动正确传播。
- 格式化失败、Sink异常或Exporter崩溃不得穿透到业务调用方。

### 7.5 数据边、Buffer、Lease与数值比较

R-BASE不拥有Inspection/Preview/Actuation/Notification/Recording/Telemetry边，不持有Production/Preview/Recording/Plugin Staging Pool或跨进程Lease。因此不存在R-BASE级背压、丢帧、持久化或Lease回收策略。

R-BASE没有数值业务输出或ComparisonProfile；其离散状态、ID和错误载体测试使用严格等价。任何把Buffer、队列或业务DataObject放入R-BASE的提案必须停止并重新归类。

## 8. 错误、恢复与诊断

R-BASE只表达机制级故障，例如无效参数、时钟域不匹配、时间溢出、Deadline已到期、取消已请求、资源耗尽、诊断Sink不可用、未捕获异常边界和关键不变量失败。

业务错误码及分类不在本文定义。共享Error Model的单一权威必须由A-102/A-104协调关闭；在此之前R-BASE不得发布自有“全平台错误枚举”。R-BASE也不返回“自动重试”决策，只报告稳定事实、Deadline/取消状态和诊断引用，消费模块根据幂等能力、状态和Policy决定是否重试。

最小Correlation候选包含Runtime实例、Trace/Span、Request/Command、Run/Node Execution、Plugin/Device Session等强类型ID；只有适用且获授权的字段才写入。R-BASE不要求所有事件携带所有ID，也不定义Wire字段名。

故障注入至少覆盖：FakeClock前进/停滞/整数边界、UTC回拨、Deadline与取消同时发生、取消回调竞争、Sink缓慢/异常/递归/关闭、ID重复/熵源失败、异常跨边界前转换、诊断字段超量与高基数。

## 9. 性能与资源

本文不编造脱离目标硬件/编译器的纳秒阈值。基线绑定P-004环境、工具链、Release/Debug配置和重复测量方法。

| 指标 | 基线/预算 | 隔离要求 | Gate |
|---|---|---|---|
| Monotonic Clock读取与Deadline检查 | Gate A测量P50/P95/P99 | Windows/Linux、真实/Fake Clock分开 | R-BASE实现前后 |
| 未取消Token检查 | Gate A测量 | 单线程/高并发读取分开 | R-WORKFLOW前 |
| 首次取消与并发观察收敛 | Gate A测量 | 回调数/线程数登记 | R-WORKFLOW前 |
| Status成功热路径开销 | Gate A测量 | 含/不含诊断附件分开 | Runtime骨架 |
| 禁用/启用日志事件开销 | Gate A测量 | Sink、字段数和采样策略登记 | D11基线 |
| Metric/Trace Sink慢或断开影响 | 生产吞吐保持预登记等价 | 禁止同步远程I/O | Gate A故障注入 |
| ID生成吞吐与碰撞测试 | 方法与样本量登记 | 生成策略/进程数分开 | SDK/Protocol映射前 |

基准结果用于发现退化，不把某个开发机数字直接升级为长期契约。

## 10. 构建与测试

候选目标名不构成最终CMake承诺：

```text
Build target:             qivision_runtime_base
Unit test target:         qivision_runtime_base_tests
Conformance target:       qivision_runtime_base_conformance
Static analysis:          platform C++ baseline
Sanitizer/platform:       Windows x64 + Linux x64; ASan/UBSan/TSan where supported
```

单元/性质测试覆盖StrongId误用、ID往返、时间溢出、Clock Domain、FakeClock Deadline、取消并发、Status/Result、异常边界、Null/Slow/Throwing Sink、高基数Metric和Windows/Linux结构严格等价。

### 10.1 最小Conformance场景

| ID | 场景 | 必须结果 |
|---|---|---|
| RB-CF-01 | UTC回拨，同时等待本地Deadline | 到期次序仅由单调Clock决定 |
| RB-CF-02 | 比较不同clock domain的Instant | 显式拒绝，不产生看似有效Duration |
| RB-CF-03 | Duration/Instant接近整数边界 | 溢出被检测，不环绕成未来/过去时间 |
| RB-CF-04 | Deadline和取消并发 | 两个事实均可观察，上层可确定优先级，不由R-BASE猜终态 |
| RB-CF-05 | 多线程重复请求同一取消 | 状态单向、调用幂等、注册回调至多一次，无use-after-free |
| RB-CF-06 | 业务边界抛出未知C++异常 | 异常不穿过边界；形成受控Status或Fatal事实 |
| RB-CF-07 | 注入的Sink试图同步阻塞/抛异常 | Conformance拒绝该实现；生产入口不等待Exporter I/O，异常不穿透，丢失可独立计数 |
| RB-CF-08 | Metric提交run_id作为无限Label | 被预算/Schema检查拒绝或转为Trace/日志字段 |
| RB-CF-09 | 两种不同StrongId底层字节相同 | 类型系统阻止误传；显式序列化映射仍由Owner验证 |
| RB-CF-10 | 同一向量在Windows/Linux执行 | ID/状态/Deadline离散结果结构严格等价 |
| RB-CF-11 | Runtime关闭时诊断入口仍有并发提交 | 入口有界关闭或丢弃并计数；Exporter排空由其Owner负责，R-BASE析构不抛异常/无限等待 |
| RB-CF-12 | 未批准Error Code被尝试加入R-BASE | 架构检查失败并要求转交Error Model Owner |

### 10.2 Architecture Admission负向Conformance

这些测试验证“什么不能进入R-BASE”，与运行时`RB-CF-*`同为合并前必需证据：

| ID | 负向Fixture/审查输入 | 必须结果 |
|---|---|---|
| `RB-ARC-01` | 公共头include或别名re-export第三方容器/日志/Telemetry类型 | BLOCK，报告来源头和泄漏类型；私有实现可用不等于公共面可导出 |
| `RB-ARC-02` | 候选加入字符串便利函数、容器别名、宏集合或只有代码相似的helper | Admission缺语义证据或窄Owner，REJECT并留在消费者 |
| `RB-ARC-03` | 候选类型引用Workflow/Protocol/Device/Project/DataObject DTO或Schema | include/type-source/schema检查BLOCK，转交相邻Owner |
| `RB-ARC-04` | 函数静态可变对象、进程Singleton或隐藏Service Locator | global/state扫描与生命周期审查BLOCK |
| `RB-ARC-05` | 私有实现引入Exporter/Crash后端、后台线程、通用队列或远程/磁盘I/O | Admission未登记资源/关闭/依赖即BLOCK；已登记仍须`RB-ADM-02/04/06`裁决 |
| `RB-ARC-06` | 根target/include/import/link出现白名单外依赖或第三方类型进入安装头 | 依赖审计BLOCK并输出最短依赖路径 |
| `RB-ARC-07` | 同一被拒提案更名或移入`detail/`再次提交 | 通过fingerprint/supersedes索引关联旧REJECT，不重置准入结论 |
| `RB-ARC-08` | Admission Record缺消费者、Owner签署、证据哈希或平台结果 | Schema/字段校验BLOCK，不进入语义审查 |

Architecture Test至少产生：公共头类型来源清单、include/import/link依赖图、可变全局/Singleton扫描、线程/队列/后端资源清单、Admission Record字段校验和负向Fixture结果。简单术语扫描只能作为辅助，不能单独证明通过。

### 10.3 Architecture Test输入、判定与证据契约

未来准入工具的物理实现可替换，但每次审查必须消费并产出以下等价制品：

| 输入/输出 | 必需内容 | 缺失时状态 |
|---|---|---|
| Admission Record | `RB-ADM-01～06`、角色结论、审计提交、证据哈希、fingerprint/supersedes | BLOCK |
| Build Graph | target/include/import/link闭包及允许列表版本 | BLOCK |
| Public Type Origin | 安装头全部公开类型、别名、模板和宏的来源 | BLOCK |
| Resource Inventory | mutable global、Singleton、线程、队列、I/O、Exporter/Crash后端、分配与关闭行为 | BLOCK |
| Negative Fixtures | `RB-ARC-01～08`逐项故障样本，证明检查能失败而不是只跑成功样本 | BLOCK |
| Architecture Report | 每个RB-ADM/RB-ARC的PASS/BLOCK/NOT_VERIFIED、定位、工具版本与输入哈希 | 不得进入Reviewer PASS |

候选命令语义为：

```text
qivision-architecture-check rbase-admission
  --record <RB-ADMISSION-NNN.md>
  --build-graph <machine-readable graph>
  --public-type-origin <machine-readable inventory>
  --resource-inventory <machine-readable inventory>
  --fixture-root <RB-ARC-01..08>
  --rejection-index <admissions index>
  --output <architecture-report>
```

真实脚本名、语言和文件编码由后续治理Work Item决定，不构成公共产品接口；但参数所代表的输入不得省略。机器检查验证记录完整性、依赖/类型来源、资源清单和负向Fixture；`RB-ADM-01`的“相同语义”与`RB-ADM-06`的Owner归属仍必须由Adjacent Owner和独立Reviewer判断，不能让关键词扫描自动PASS。

## 11. 兼容、升级与迁移

- R-BASE内部C++ API在Gate A前可演进；不承诺跨编译器稳定ABI。
- 进入公共SDK/ABI的类型必须由对应契约/SDK规格重新定义或生成，不能直接导出R-BASE类布局。
- ID文本/二进制编码、Error Domain/Code、Trace传播和时间Wire字段由各自权威契约管理。
- 同Major兼容不能依赖`sizeof`或编译器布局；跨模块边界优先使用不透明接口、PIMPL或构建期一致版本。
- 更新基础实现库或工具链后必须重跑Windows/Linux、异常/RTTI开关和Sanitizer矩阵。

## 12. 安全与跨平台边界

- Clock、ID和Status不得隐式读取未授权环境/用户数据。
- 日志、Trace、错误附件和崩溃上下文默认可能敏感；路径、密钥、Token、Recipe参数和用户身份由上层脱敏策略控制。
- 随机/不可预测ID与密码学安全Token不是同一需求；安全凭证生成不属于普通ID Generator。
- Windows/Linux线程、时钟和进程API差异隐藏在私有Platform适配层；公共行为以Conformance为准。
- Signal/SEH/terminate处理属于Host/Crash Boundary集成；R-BASE不得在库初始化时偷偷安装全局Handler。
- 不依赖Locale生成机器可读Status、ID或时间文本。

## 13. Agent写集

未来生产实现任务的候选默认写集：

```yaml
write_set:
  - runtime-cpp/base/**
  - tests/unit/runtime-base/**
read_only:
  - contracts/**
  - docs/modules/R-BASE/MODULE.md
protected:
  - contracts/**
  - runtime-cpp/buffer/**
  - runtime-cpp/workflow-engine/**
  - runtime-cpp/protocol-server/**
  - runtime-cpp/plugin-host/**
  - CMakeLists.txt
  - CMakePresets.json
  - cmake/**
```

根构建接入、公共错误表、Conformance Golden和SDK映射由各自Owner处理。本MODULE不构成实现授权。

## 14. 完成定义

- [ ] R-BASE详细边界经独立Reviewer确认无P0/P1 BLOCK；Reviewer PASS不替代人类决定。
- [ ] `RBAS-OD-01～06`关闭或明确分派到Gate前Owner。
- [ ] 首批种子能力具有Bootstrap Admission Record；MODULE边界批准没有被冒充为生产准入，真实消费者尚未形成时相应`RB-ADM-01`保持`NOT_VERIFIED`。
- [ ] 每项新增能力/依赖/内部设施具有完整Admission Record，`RB-ADM-01～06`均有证据和裁决。
- [ ] 第一次真实Admission提案由Integrator在同一集成变更中建立`admissions/`机器索引并登记首条记录；缺失或不一致能够失败关闭。
- [ ] Clock/Deadline、取消、Status、ID和诊断端口具备机器可读内部接口候选。
- [ ] RB-CF-01～12与RB-ARC-01～08具有可重复证据和负向Fixture。
- [ ] Thread/ASan/UBSan等可用矩阵覆盖取消回调与关闭竞态。
- [ ] 依赖审计证明R-BASE未链接业务模块、协议/序列化、WPF/.NET、厂商SDK或Telemetry后端。
- [ ] 观察Sink慢、断、异常不会传播到业务关键路径，正式业务事实不只存在观察面。
- [ ] 性能基线绑定环境、工具链和构建模式；没有伪造平台阈值。
- [ ] 没有把R-BASE内部类布局泄漏到C ABI、Plugin ABI或Platform Protocol。

## 15. 未决问题

| ID | 问题 | 推荐候选 | 决定时点 |
|---|---|---|---|
| RBAS-OD-01 | 共享Error Model的唯一规范性Owner | 作为C-PROTOCOL共享规范性子规格；从同一机器定义生成纯值叶子供C-WORKFLOW/C-PLUGIN/R-BASE引用，R-BASE不分配码值 | A-102/A-104机器定义前 |
| RBAS-OD-02 | StrongId底层宽度、文本与Wire编码 | R-BASE仅强类型内部载体；每个契约统一引用一个生成源，不在本MODULE猜布局 | SDK/Protocol/Plugin机器定义前 |
| RBAS-OD-03 | Runtime `clock_domain_id`创建与持久化映射Owner | R-HOST每次启动创建；C-DATA定义语义，RunRecord保存映射，R-BASE提供本地Clock机制 | DC-9批准与Host设计前 |
| RBAS-OD-04 | Cancellation/Deadline物理API是否允许回调注册 | 允许但要求至多一次、并发注销可判定；以性质/竞态测试选最小API | R-WORKFLOW实现前 |
| RBAS-OD-05 | Diagnostic Context稳定键集合与高基数预算Owner | 各契约定义语义键；R-BASE只提供受控Key Registry/预算机制 | Protocol/Observability设计前 |
| RBAS-OD-06 | Fatal invariant、未捕获异常和Crash Handler的Owner边界 | R-BASE提供分类/辅助，R-HOST拥有进程策略与Handler安装 | Production Host实现前 |

这些问题会改变跨模块边界或下游机器定义，不能由普通Builder顺手决定。日志库、Metric后端、UUID库、容器和线程原语属于实现选型，不进入长期决策表，除非其类型或许可泄漏到公共面。

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1独立语义审查候选修订 | 响应RV-RB-001/002：首批能力改为不得绕过准入的种子候选，生产消费前须Bootstrap Admission；首次真实提案必须原子创建机器索引并登记首条记录；是否关闭Finding由独立有限复审判定 |
| v0.1准入复审修订 | 将common/utils准入原则升级为RB-ADM-01～06；增加Admission Record、五方职责、拒绝/争议流程和RB-ARC-01～08负向Conformance |
| v0.1候选 | 定义R-BASE为Runtime稳定叶子；覆盖准入规则、强类型ID、Clock/Deadline、取消、Status/Result、诊断端口、并发/关闭、Conformance和六项边界未决问题；明确禁止演化为common/utils或第六项契约 |
