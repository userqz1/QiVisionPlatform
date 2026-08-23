# QiVision Plugin Contract — Minimal Candidate

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | **最小候选，未批准，不得作为生产ABI或SDK承诺** |
| 契约角色 | C-PLUGIN：五项长期契约之一 |
| 架构来源 | [总体架构](./QiVision通用视觉平台_总体架构设计_v0.4.md) · [第三方插件体系](./QiVision第三方插件体系设计_v0.1.md) · [模块边界](./QiVision_模块边界与依赖规则_v0.1.md) |
| Profile候选 | [Device & Industrial I/O Profile](./QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md) |

## 1. 定位与非范围

### PL-001　唯一责任

C-PLUGIN定义插件作为安装、信任、隔离和版本单元时的共同语义：身份、Manifest、能力注册、Host/Plugin生命周期、执行模式、资源与错误边界、权限、依赖解析、兼容和诊断。

Plugin不是Workflow节点。一个Plugin可以注册零到多个Node Type、Device Provider、Codec、Storage Provider或Accelerator Backend；这些能力的领域行为由对应Profile和上游契约定义。

### PL-002　不重复其他权威

C-PLUGIN不得重新定义：

- C-DATA的类型、单位、坐标、时间、来源、Buffer访问不变量和数值等价；
- C-WORKFLOW的节点角色、端口、DAG、Run、取消、Deadline、重试、交付和ExternalEffect事实；
- C-PROJECT的Project/Recipe Revision、资源引用、部署包和策略；
- C-PROTOCOL的远程会话、命令、状态、事件、Capability协商和错误编码；
- 数据管理架构的Artifact、RunRecord、Recording、Retention和跨进程Lease回收。

### PL-003　物理接口非范围

本候选不选择C ABI函数表、IDL、RPC、序列化、共享内存描述符、签名算法、证书体系、包容器、线程库或进程沙箱技术。进程内与隔离执行必须共享可观察语义，但不要求相同二进制表示。

### PL-004　禁止实现特例反向定义契约

官方插件、首个相机、现有QiVision算法Adapter或任何客户插件均不得要求Runtime Core增加私有后门。不能满足契约的实现必须转换、声明降级/缺失能力或拒绝加载。

## 2. 身份与不可变制品

| 条款 | 候选规则 |
|---|---|
| **PL-010** | `plugin_id`是跨版本稳定的逻辑身份，推荐反向域名命名；显示名、DLL名、安装目录和本机路径均不是身份。 |
| **PL-011** | `plugin_version`描述插件包的语义版本；同一`plugin_id + plugin_version`不得指向不同内容而仍声称同一制品。 |
| **PL-012** | 每个可加载包必须具有全内容摘要`package_digest`；部署与Run复现引用必须能定位精确摘要。 |
| **PL-013** | `publisher_id`、签名/验证事实和信任等级相互独立；有publisher字段不等于签名有效，有签名不等于已受信任。 |
| **PL-014** | 安装实例、加载实例、隔离Host实例和Capability实例具有不同运行时身份，不得用`plugin_id`代替实例ID。 |
| **PL-015** | Project/Deployment只保存稳定ID、允许版本范围、精确锁定结果和摘要，不保存本机DLL绝对路径或运行时句柄。 |

## 3. Manifest候选

Manifest至少表达以下语言无关事实：

```text
identity        plugin_id · plugin_version · publisher_id · package_digest
compatibility   required_host_api · supported_platforms · architecture
execution       supported_modes · requested_isolation · in-process eligibility
capabilities    provided descriptors · required capabilities
resources       CPU/GPU/memory/thread/session estimates and hard requirements
permissions     filesystem · network · device · process · secret-reference needs
dependencies    runtime/vendor dependencies · conflicts · load constraints
licensing       platform features · third-party notices · redistribution responsibility
diagnostics     help/support identity · symbols/diagnostic availability
```

| 条款 | 候选规则 |
|---|---|
| **PL-020** | Manifest必须可在执行插件代码前解析和校验；发现元数据不得要求先加载不受信任二进制。 |
| **PL-021** | 必需字段未知、完整性失败、目标平台不匹配或Host API不兼容时必须拒绝，不得猜测默认值继续。 |
| **PL-022** | 可选字段未知可以保留并忽略，但不得改变已知必需字段语义；未知权限默认拒绝。 |
| **PL-023** | 运行时实际能力与Manifest不一致时，以可验证事实触发拒绝/隔离；不得静默扩大权限或能力。 |
| **PL-024** | 厂商驱动、固件、运行库、管理员/root要求和再分发责任必须显式声明；平台跨平台不推导插件跨平台。 |
| **PL-025** | Manifest Schema独立版本化；Schema Major不兼容，Minor只允许同Major的兼容扩展。 |

## 4. 能力注册与解析

### PL-030　能力描述

每项能力至少由稳定`capability_id`、Profile ID/版本、实现版本、提供者插件、目标平台、配置Schema引用、资源/并发声明和可用性诊断描述。Capability ID不是Node Type ID、设备ID或插件ID。

### PL-031　能力种类

核心注册面必须能够表达：

- Workflow Node Type Provider；
- Device/Industrial I/O Provider；
- Codec/Storage Provider；
- Accelerator Backend；
- Integration Provider；
- 只提供服务、不注册Workflow节点的能力。

新增Profile可以增加描述字段和Conformance，但不得削弱C-PLUGIN核心生命周期、错误、权限和资源规则。

### PL-032　注册原子性

一次Plugin实例初始化产生的注册集合必须作为一个可验证单元提交。验证失败不能留下部分可见Node Type、Provider或Backend；Host只有在注册集合完整接受后才发布Capability Catalog代次。

### PL-033　依赖解析

插件依赖以所需Capability/Profile/版本和约束声明，由Host解析。插件A不得通过包含插件B私有头、查找其DLL或调用未声明入口形成隐式插件间依赖。

### PL-034　冲突与选择

多个实现满足同一Capability时，选择必须来自已批准部署策略和锁定结果；目录顺序、加载顺序和“最后注册者覆盖”均不构成合法选择规则。

### PL-035　撤销与代次

Capability Catalog具有代次。Plugin停止、Host崩溃、授权失效或健康状态不再满足要求时，相关能力必须撤销或标为不可用；新Run不得继续使用陈旧代次。

### PL-036　Workflow与Project引用

Node端口与执行语义由C-WORKFLOW拥有；Deployment的插件版本/摘要锁定由C-PROJECT拥有。C-PLUGIN只提供可解析的能力事实和兼容结果。

## 5. Host与Plugin生命周期

```plantuml
@startuml
' UML 2.0 state machine
title 5. Host与Plugin生命周期
hide empty description
skinparam shadowing false
[*] --> Discovered
Discovered --> Validated
Validated --> Loaded
Loaded --> Initializing
Initializing --> Ready
Ready --> Stopping
Stopping --> Unloaded
Initializing --> Faulted
Ready --> Faulted
Faulted --> Quarantined
Quarantined --> Validated: explicit reset / approved retry
@enduml
```

| 条款 | 候选规则 |
|---|---|
| **PL-040** | `Discovered`只表示Manifest可见；`Validated`表示完整性、兼容、信任、权限和依赖检查满足当前策略；二者均不执行插件业务代码。 |
| **PL-041** | `Ready`只在初始化和注册集合原子接受后成立；初始化部分成功不得发布能力。 |
| **PL-042** | Host停止顺序为：禁止新调用、传播取消/Deadline、等待有界收敛、撤销能力、释放插件资源、卸载/终止Host。 |
| **PL-043** | 插件必须声明调用并发、重入和回调规则；未声明时Host按最保守的非并发、非重入处理。 |
| **PL-044** | Stop完成后不得产生新回调、发布数据或访问Host资源；迟到调用必须以实例代次拒绝。 |
| **PL-045** | 第一版不承诺生产热升级。升级要求停止受影响Job/Session并重新验证完整依赖闭包。 |
| **PL-046** | 自动重启Plugin/Host必须有界并受策略约束；旧调用、Buffer、Session和Capability实例不能嫁接到新实例。 |

## 6. 执行模式、信任与隔离

| 条款 | 候选规则 |
|---|---|
| **PL-050** | 执行模式至少可表达`in-process`与`isolated-host`；Manifest声明支持模式，部署策略选择实际模式。 |
| **PL-051** | `in-process`是经认证授予的资格，不是插件自报即可获得；缺少资格时不得降级安全策略强行加载。 |
| **PL-052** | Built-in、Certified、Private、Unverified等信任分类必须与执行模式分开；信任等级不自动证明ABI安全或资源行为。 |
| **PL-053** | 隔离Host崩溃不得终止Production Runtime；受影响执行必须明确失败/取消/unknown，不能生成默认值或虚假成功。 |
| **PL-054** | 进程内崩溃可能破坏Runtime，必须通过更高强度ABI、压力、泄漏、死锁和供应链认证；本候选不淡化该风险。 |
| **PL-055** | 两种模式对状态码、取消、Deadline、Capability、数据/副作用事实和诊断具有相同语义；性能和故障域差异必须可观察。 |
| **PL-056** | 隔离边界不得借助无界队列、无限共享内存或自动重试隐藏资源不足和故障。 |

## 7. Host能力与依赖反转

Host可以通过受控能力向插件提供日志、指标、时间、取消、Buffer、Artifact请求、配置/Secret引用解析和诊断发布，但每项必须版本化、授权且有明确生命周期。

| 条款 | 候选规则 |
|---|---|
| **PL-060** | 插件只依赖公开Host能力，不包含Runtime私有头、不访问私有数据库/存储根目录、不定位其他插件二进制。 |
| **PL-061** | Host分配的对象由Host释放规则管理；插件分配的对象由插件显式释放规则管理；不得跨边界混用未知Allocator。 |
| **PL-062** | Host能力句柄具有实例/代次和作用域；缓存超出作用域后必须拒绝，不能凭整数值再次使用。 |
| **PL-063** | 日志和诊断调用不得反向阻塞生产热路径；资源耗尽必须有界失败并可观察。 |
| **PL-064** | Secret只以受控引用/短作用域能力提供；Manifest、Project、日志、诊断和崩溃包不得泄漏明文。 |
| **PL-065** | 插件需要持久化制品时通过受权Artifact/Recording能力请求，不直接写平台私有存储并伪造ArtifactRef。 |

## 8. 数据、Buffer与资源预算

| 条款 | 候选规则 |
|---|---|
| **PL-070** | 插件只能在授予的View/Lease作用域访问Buffer；不得持久化句柄或在Publish后修改不可变输出。 |
| **PL-071** | 输出只有在Host接受发布后才成为平台可见数据；失败发布不能留下虚假DataRef或lineage。 |
| **PL-072** | 隔离插件默认使用独立Plugin Staging/会话导出区，不跨进程钉住Production Pool。 |
| **PL-073** | 跨进程Lease超时只进入suspect/停止续租；确认持有进程死亡或被终止且映射关闭后才可复用，否则quarantine。 |
| **PL-074** | 插件声明CPU、GPU、内存、线程、并发和外部Session需求；Host应用有界预算并对拒绝/耗尽给出结构化事实。 |
| **PL-075** | Preview、Recording和诊断消费者不得通过插件反压Production；交付策略由Workflow/DM拥有。 |
| **PL-076** | GPU/设备原生资源若跨插件边界，必须由后续Profile与SDK规格显式定义所有权、同步和后端兼容；默认不允许传递私有对象。 |

## 9. 调用、取消、错误与外部副作用

| 条款 | 候选规则 |
|---|---|
| **PL-080** | 每次调用具有调用ID、实例代次、Deadline和取消上下文；超期或旧代次调用不得产生新的可避免工作。 |
| **PL-081** | 取消是协作请求，不证明工作或外部副作用未发生；插件必须报告实际收敛状态。 |
| **PL-082** | 错误至少保留稳定分类、来源、重试性、影响范围和诊断引用；厂商码可附加但不能替代公共分类。 |
| **PL-083** | 异常、崩溃、超时、资源耗尽、协议断开和非法返回均不得越过边界成为未定义成功。 |
| **PL-084** | 插件不得自行决定Run/Job重试；只报告错误与幂等/查询能力，由Workflow和Project Policy决定。 |
| **PL-085** | 产生外部副作用的能力必须声明effect ID去重、状态查询和确认层级；传输成功不得冒充物理成功。 |
| **PL-086** | 发送后确认丢失且无法证明结果时返回`unknown`，不得在无幂等/回查能力时盲重发。 |
| **PL-087** | Actuation关键路径不等待磁盘；ExternalEffectRecord与RequiredEvidenceGapAfterActuation语义引用WF/DM，不由插件重定义。 |

## 10. 版本、兼容和依赖闭包

必须分别记录：Host API版本、Plugin包版本、Manifest Schema版本、Capability/Profile版本、Node Type/Provider版本和内容摘要。一个“插件版本”不能代替全部版本轴。

| 条款 | 候选规则 |
|---|---|
| **PL-090** | Host API同Major内只允许兼容扩展；Plugin声明所需Major和最小Minor，Host必须显式协商或拒绝。 |
| **PL-091** | Plugin包破坏性行为变化升Major；新增兼容能力可升Minor；实现修复可升Patch，但不能借Patch改变已登记语义。 |
| **PL-092** | Capability/Profile破坏性变化注册新Major；旧Project引用不能被同名新语义静默接管。 |
| **PL-093** | 部署解析产生不可变依赖闭包，至少包含插件版本/摘要、Profile版本、驱动/运行库和授权/平台要求。 |
| **PL-094** | 运行时环境与锁定闭包不一致时在启动Job前拒绝；不得从目录中选择“看起来可用”的替代DLL。 |
| **PL-095** | 循环依赖、未满足必需Capability、冲突依赖或未知必需版本均必须拒绝并给出依赖路径。 |
| **PL-096** | Replay/Execution Reproduction只有在Project要求的插件/算法/模型/Runtime闭包完整时才能宣称相应复现等级。 |

## 11. 权限、安全与供应链

| 条款 | 候选规则 |
|---|---|
| **PL-100** | 权限必须显式、最小化并在执行代码前校验；未知权限默认拒绝。 |
| **PL-101** | 文件、网络、设备、进程、GPU、Secret和管理员/root需求分别声明，不能用单一`fullTrust`掩盖。 |
| **PL-102** | 包摘要、签名事实、证书/发布者信任、撤销状态和加载策略分别记录；其中任一项不能替代其他项。 |
| **PL-103** | Production默认拒绝Unverified插件；开发模式放宽必须可见、可审计且不改变生产部署包信任事实。 |
| **PL-104** | 第三方依赖、许可证、再分发权和已知运行库冲突必须进入Manifest/随包清单；Plugin SDK不替发布者取得授权。 |
| **PL-105** | 隔离Host权限不得因“插件需要方便调试”自动继承Runtime全部权限；调试例外不能进入Production默认。 |
| **PL-106** | 插件更新、回滚、撤销和隔离动作必须保留审计事实；第一版不要求在线市场或自动热更新。 |

## 12. 诊断与可观察性

| 条款 | 候选规则 |
|---|---|
| **PL-110** | Runtime必须能在不执行插件业务入口的情况下显示Manifest、兼容、信任、权限和不可用原因。 |
| **PL-111** | 生命周期转换、注册/撤销、Host重启、超时、资源耗尽和隔离均产生结构化事件与指标。 |
| **PL-112** | 插件日志携带plugin/instance/call/run或session关联；不得只写不可关联的自由文本。 |
| **PL-113** | 诊断不得暴露Secret、客户数据、未授权载荷或私有内存；崩溃包遵守相同规则。 |
| **PL-114** | Studio只通过Runtime/Protocol读取插件描述与诊断，不加载原生插件；`devicectl`遵守相同事实来源。 |
| **PL-115** | 诊断缺失或遥测投递失败不能伪造插件成功；生产结果事实与诊断传输状态分开。 |

## 13. Profile扩展规则

| Profile | C-PLUGIN提供 | Profile拥有 |
|---|---|---|
| Algorithm/Capability | 生命周期、注册、Buffer、错误、隔离、版本 | Node参数、算法能力、确定性/ComparisonProfile要求 |
| Device & Industrial I/O | 生命周期、Provider注册、权限、资源、错误 | Device Session、采集、触发、参数、动作确认与诊断 |
| Codec/Storage | 生命周期、权限、资源、错误 | 编码、格式、读写能力与兼容 |
| Accelerator | 生命周期、依赖、资源、平台能力 | 后端资源、模型/设备兼容与同步 |
| Integration | 生命周期、权限、错误、ExternalEffect引用 | PLC/MES/机器人协议能力和确认事实 |

- **PL-120**：Profile具有稳定ID和独立版本，并声明依赖的C-PLUGIN版本范围。
- **PL-121**：Profile可以收紧权限、资源、失败和认证要求，不得放宽核心不变量。
- **PL-122**：Profile私有扩展必须命名空间隔离；未知必需扩展导致拒绝，未知可选扩展可以保留/忽略。
- **PL-123**：一个插件提供多个Profile时，每项能力独立描述；某Profile不可用不自动证明整个插件不可加载，除非Manifest声明其为原子必需集合。
- **PL-124**：Profile不能要求插件间私有调用；共享服务通过Host Capability或已批准平台契约协调。

## 14. 上游依赖与前向回看

| 候选来源 | 本文消费 | 状态/回看 |
|---|---|---|
| DC-11～DC-13 | PL-070～PL-076、PL-096 | Buffer访问、DataRef/lineage批准后回看 |
| DM-3～DM-6、DM-14 | PL-072～PL-075 | Pool/Lease/Preview隔离批准后回看 |
| DM-9、DM-10、DM-15 | PL-081、PL-085～PL-087 | ExternalEffect/unknown/Evidence Gap批准后回看 |
| WF-020～WF-052 | PL-030～PL-036、PL-074～PL-075、PL-084 | Node/端口/交付/重试候选变更后回看 |
| WF-080～WF-083 | PL-085～PL-087 | Sink确认与Actuation隔离回看 |
| PRJ-016～PRJ-023 | PL-010～PL-025、PL-090～PL-096 | 部署锁定、迁移和兼容回看 |
| PRJ-024～PRJ-032 | PL-084～PL-087、PL-096 | Policy与复现等级回看 |
| Platform Protocol Capability/错误/诊断 | PL-030～PL-036、PL-082、PL-110～PL-115 | 仅引用远程表达，不复制服务语义 |
| Device/I/O Profile HW条款 | PL-120～PL-124 | Profile批准前必须以本契约批准快照重验 |

上述均为候选依赖。本文出现条款名不代表其来源已批准，也不允许C-PLUGIN成为循环批准依据。

## 15. 开放项

| ID | 开放问题 | 推荐起点 | 冻结时点 |
|---|---|---|---|
| **PL-OD-01** | 进程内Host API物理C ABI | 不透明句柄+版本函数表 | SDK Interface/Plugin ABI起草时 |
| **PL-OD-02** | 隔离Plugin Protocol与共享内存表示 | 与进程内共享语义，不共享二进制布局 | Plugin Protocol Spike前 |
| **PL-OD-03** | 包容器、签名和证书/撤销技术 | 保留语义位置，不提前选算法 | 首个Production安装包前 |
| **PL-OD-04** | 细粒度权限与OS沙箱映射 | Manifest权限→平台抽象→OS策略 | 隔离Host生产化前 |
| **PL-OD-05** | Plugin依赖求解与版本冲突算法 | 部署时生成不可变闭包 | A-1xx机器可读Manifest前 |
| **PL-OD-06** | in-process认证门与复认证周期 | 官方/Certified专项测试 | Plugin SDK 1.0前 |
| **PL-OD-07** | Host按插件还是插件组隔离 | 默认单插件，按证据优化 | 隔离性能基线后 |
| **PL-OD-08** | 运行时热升级 | 首版不支持 | 独立产品决策后 |
| **PL-OD-09** | 公共市场、在线撤销和漏洞公告 | 不进首版 | 真实生态需求后 |

## 16. 最小Conformance

| ID | 场景 | 必须证明 |
|---|---|---|
| **PL-CF-01** | 未执行代码解析Manifest | 发现与基础校验不加载插件业务入口 |
| **PL-CF-02** | 摘要/签名/必需字段损坏 | 加载前拒绝并定位原因 |
| **PL-CF-03** | 目标OS/架构/Host API不兼容 | 部署/加载前拒绝，不尝试运行 |
| **PL-CF-04** | 注册集合中一项非法 | 全部注册不可见，无部分Catalog污染 |
| **PL-CF-05** | 两插件提供同一Capability | 按锁定策略选择或明确冲突，不按加载顺序 |
| **PL-CF-06** | 隐式/循环依赖 | 输出完整依赖路径并拒绝 |
| **PL-CF-07** | 初始化失败 | 不进入Ready，不发布能力，资源收敛 |
| **PL-CF-08** | Stop与迟到回调竞态 | Stop后回调被代次拒绝，无释放后访问 |
| **PL-CF-09** | 隔离Host崩溃 | Runtime存活，执行明确失败，无虚假输出 |
| **PL-CF-10** | Host重启 | 旧句柄/调用/能力实例不能进入新代次 |
| **PL-CF-11** | 取消/Deadline外溢 | 实际收敛或unknown可见，不宣称未发生 |
| **PL-CF-12** | Buffer过期与Publish失败 | 旧View不可访问，无虚假DataRef/lineage |
| **PL-CF-13** | 跨进程持有者失联 | suspect/quarantine规则成立，不凭超时复用 |
| **PL-CF-14** | 资源预算耗尽 | 有界拒绝和指标，不扩为无界队列 |
| **PL-CF-15** | ExternalEffect确认丢失 | 能力如实返回unknown且不盲重发 |
| **PL-CF-16** | Secret/权限检查 | 未声明权限拒绝，诊断无明文Secret |
| **PL-CF-17** | 同Major旧Plugin/Manifest | 在声明兼容窗口加载或给出规定拒绝 |
| **PL-CF-18** | 未知必需Profile扩展 | 拒绝；未知可选扩展按规则处理 |
| **PL-CF-19** | Studio离线查看缺失插件项目 | 可查看描述但不可误发布为可运行 |
| **PL-CF-20** | 独立实现者黑盒插件 | 只凭候选SDK/文档实现，不含Runtime私有头 |
| **PL-CF-21** | 进程内专项故障 | 泄漏、死锁、异常、堆边界与长期压力满足认证门 |
| **PL-CF-22** | Windows/Linux能力矩阵 | 平台契约一致，插件平台缺失显式可诊断 |

## 17. A-1xx提升条件

本候选进入Gate A有限批准范围前必须：

1. DC/DM相关批次批准，并对§14逐条回看；
2. C-WORKFLOW/C-PROJECT/C-PROTOCOL至少批准被本文引用的最小语义；
3. 单一Contract Editor在`contracts/plugin/**`产出机器可读Manifest Schema和语言无关Conformance向量；
4. SDK Interface与Plugin ABI分别起草，物理接口不得反向改写本文语义；
5. Replay、Mock Process、Result Sink及至少一个零节点插件覆盖PL-CF核心场景；
6. 隔离Host Spike证明崩溃、取消、资源和Buffer代次语义；
7. 未参与Runtime实现的人只凭候选SDK完成黑盒插件；
8. 独立Reviewer无P0/P1 BLOCK；
9. Human Contract Owner签署带源文件哈希与批准范围的Decision Record。

有限批准只解锁Gate A明确消费的Manifest、注册和生命周期范围，不等于Plugin SDK 1.0、进程内认证体系或公共生态发布。

## 18. 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 | 建立C-PLUGIN最小候选：插件身份、Manifest、能力注册、生命周期、隔离/信任、Host能力、Buffer/资源、错误/外部副作用、版本/依赖、安全、诊断、Profile扩展、9项开放项、22项Conformance和提升条件；不冻结ABI/IDL |

