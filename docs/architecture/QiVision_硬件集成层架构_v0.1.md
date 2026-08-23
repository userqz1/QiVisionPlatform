# QiVision 硬件集成层架构

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | 架构候选，待独立评审；不构成Plugin Contract批准 |
| 日期 | 2026-08-11 |
| 适用范围 | 2D/3D相机、采集卡、光源、数字IO、触发器、运动控制卡、PLC与机器人集成 |
| 下游Profile | [Device & Industrial I/O Plugin Profile最小候选](./QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md) |

## 1. 结论

QiVision需要硬件集成层，但它不应是一个把所有厂商SDK包成同一组大接口的“万能HAL”。长期结构应拆成五个责任不同的部分：

```text
Studio / Operator / 客户应用
          │ Platform Protocol / Platform SDK
          ▼
Runtime Device Service（候选R-DEVICE）
  身份 · 会话 · 参数事务 · 健康 · 恢复 · 能力目录
          │ Device & Industrial I/O Profile
          ▼
Plugin Host + Vendor Adapter
  厂商对象生命周期 · 类型转换 · 回调桥接 · 错误翻译
          │ 厂商SDK/驱动
          ▼
相机 · 采集卡 · IO/触发 · 光源 · 运动卡 · PLC · 机器人
```

核心判断：

1. **设备不是普通的单次Workflow节点。** 设备连接、独占会话、参数和健康状态跨越多个Run，必须由Runtime拥有长期生命周期。
2. **Workflow节点只消费设备能力。** `AcquireFrame`、`WaitDigitalInput`、`MoveAbsolute`等节点通过受控Device Session调用能力，不自行创建厂商SDK对象。
3. **设备差异通过能力组合表达。** 不设计继承层次庞大的`ICamera/IMotionCard/IEverythingDevice`；设备声明它支持哪些Profile Capability。
4. **平台契约定义语义，Adapter迁就设备。** 某设备不能直接提供平台时间、单位或错误语义时，由Adapter转换、降级声明或显式不支持，不能反向放宽公共契约。
5. **硬件集成Profile属于Plugin Contract。** 它不是第六项长期契约，也不允许重新定义Data、Workflow、Project或Platform Protocol已有语义。

## 2. 产品边界

### 2.1 平台负责

- 发现Provider与设备，生成稳定、可诊断的身份；
- 建立、仲裁和关闭设备会话；
- 读取参数Schema，验证并应用参数集；
- 管理采集/触发/IO/动作请求的取消、Deadline和状态；
- 把厂商帧转成Data Contract对象并维护Buffer生命周期；
- 记录掉帧、断线、重连、配置代次和动作确认；
- 在部署前检查OS、架构、驱动、固件、权限和插件Capability；
- 通过Platform Protocol向Studio、Operator、SDK和`qivision-devicectl`暴露诊断事实；
- 对插件故障执行隔离、熔断和显式恢复策略。

### 2.2 平台不负责

- 安全联锁、急停、安全认证和人员防护；
- 微秒级硬实时闭环、伺服环和高速轨迹插补；
- 替代PLC、机器人控制器、运动控制器或厂商配置工具；
- 自动保证任意厂商设备在Windows/Linux均可用；
- 把厂商SDK对象、枚举值或错误码泄漏到公共契约；
- 在设备断线重连后静默继续旧Run；
- 在无法证明外部动作结果时把命令发送成功写成物理成功。

## 3. 责任模块

| 模块 | 长期责任 | 明确不做 |
|---|---|---|
| C-PLUGIN Device/I/O Profile | 设备身份、Capability、会话、参数、事件、动作和诊断语义 | 厂商API、C ABI物理布局、传输选型 |
| **R-DEVICE（候选）** | Runtime内的设备目录、会话仲裁、配置代次、健康与恢复协调 | 直接链接任一厂商SDK、执行Workflow |
| R-PLUGIN | 插件发现、校验、信任、装载和隔离Host生命周期 | 解释相机参数和动作业务语义 |
| R-ADAPTER | 具体厂商桥接；厂商对象、线程和驱动依赖全部封装于此 | 项目/Recipe持久化、Workflow拓扑、UI |
| R-BUFFER | Production Buffer、Lease、generation和导出区 | 设备重连策略、厂商Buffer对象持久化 |
| R-WORKFLOW | 在Run内调用已绑定设备能力，传播取消/Deadline并记录输入与结果 | 枚举设备、打开厂商SDK、拥有长期连接 |
| R-PROTOCOL | 设备服务与诊断DTO映射、Capability协商 | 直接调用Adapter私有入口 |
| T-DEVICECTL | 跨平台枚举、连接测试、单帧抓取、网络和诊断 | 项目编辑、生产Workflow执行 |
| Studio | 参数编辑、目标机能力显示和调试交互 | 加载设备DLL或持有厂商对象 |

### 3.1 为什么需要候选R-DEVICE

现有`R-ADAPTER`描述了厂商适配实现，`R-PLUGIN`描述了装载与隔离，但尚无模块拥有“设备跨Run的长期状态”。若把该状态放进Workflow节点，会产生四个失败模式：

- 同一相机被多个节点重复打开；
- Recipe切换、Run取消和Runtime关闭时资源释放顺序不一致；
- 断线重连绕过统一策略，旧句柄在新连接上继续使用；
- Studio诊断与生产执行看到两份不同设备状态。

因此推荐在模块评审后增加`R-DEVICE / runtime-cpp/device-service`。在批准前，这只是候选责任，不得由Builder顺手创建公共接口。

## 4. 能力组合模型

设备通过稳定Capability ID组合，而不是通过厂商或产品类别决定行为：

| Capability族 | 典型能力 |
|---|---|
| Discovery | 本机/网段发现、可访问性探测、基础身份 |
| Acquisition | 单帧、连续流、Buffer发布、丢帧统计 |
| Trigger | 软件触发、外部触发、Arm/Disarm、触发关联 |
| Digital I/O | 输入观察、边沿等待、输出动作 |
| Lighting | 通道强度、频闪、触发同步 |
| Counter/Encoder | 计数、位置读取、锁存 |
| Motion Axis/Group | 高层位置命令、状态与完成观察 |
| Industrial Integration | PLC/机器人变量、命令与事件 |
| Diagnostics | 驱动、固件、链路、温度、丢包和厂商诊断 |

一个GigE相机可以组合Discovery + Acquisition + Trigger + Diagnostics；一张采集卡可以组合Acquisition + Trigger + Digital I/O；运动卡可以组合Digital I/O + Encoder + Motion。公共Profile不为每个组合创造新接口类型。

## 5. 身份、绑定与会话

### 5.1 三种身份必须分开

| 身份 | 用途 | 是否持久化 |
|---|---|---|
| `provider_id` | 标识插件Provider与实现版本 | 是 |
| `device_instance_id` | Provider给出的物理/逻辑设备稳定身份 | 是，但需记录稳定性等级 |
| `session_id + session_epoch` | 一次Runtime连接与重连代次 | 否，进入诊断与RunRecord |

IP地址、USB路径、PCIe槽位和发现顺序通常是定位线索，不自动等于稳定身份。Project/Recipe应保存`DeviceSelector`：Provider、Capability约束、稳定ID或经人确认的匹配规则；部署解析后生成Binding Record。不得持久化厂商SDK指针或本机绝对DLL路径。

### 5.2 会话仲裁

设备打开策略至少支持：

- `exclusive`：生产采集或厂商只允许单客户端；
- `shared-read`：只读诊断可以共享；
- `monitor-only`：不改变参数、不触发动作；
- `vendor-defined`：能力必须显式声明，不能由调用者猜测。

Studio、Runtime和`devicectl`争用设备时必须得到结构化`busy/owner_kind/retryability`，不得靠“打开失败”字符串推断。Production Session默认优先，诊断工具不得抢占或复位正在生产的设备。

## 6. 生命周期与代次

公共基础状态只描述所有设备共有的连接事实：

```plantuml
@startuml
' UML 2.0 state machine
title 6. 生命周期与代次
hide empty description
skinparam shadowing false
[*] --> Discovered
Discovered --> Opening
Opening --> Ready
Ready --> Closing
Closing --> Discovered
Opening --> Faulted
Ready --> Suspect
Suspect --> Recovering
Recovering --> Ready: 新session_epoch
Recovering --> Faulted
Faulted --> Opening: 显式策略/人工重试
@enduml
```

Streaming、Armed、Moving等属于Capability子状态，不能强塞进所有设备共有状态机。每次成功重连必须增加`session_epoch`；旧epoch的请求、回调、Buffer描述符和完成事件全部判为陈旧，不得嫁接到新设备会话。

设备丢失后：

1. Adapter立即停止发布新权威数据并上报连接事实；
2. R-DEVICE将会话置为Suspect/Recovering，阻止新动作；
3. 当前Run按Workflow/Job策略失败、取消或等待有界恢复；
4. 重连后重新验证身份、Capability和配置摘要；
5. 只有显式策略允许时才进入下一Run，旧Run不自动复活。

## 7. 参数与配置代次

参数Schema至少表达：类型、单位、范围/枚举、读写性、默认值、可见条件、是否需要停止采集/重新打开/重启设备，以及敏感字段标记。Studio只消费Schema，不链接厂商SDK。

配置采用`validate → prepare → apply → verify → publish generation`语义：

- 能原子应用的设备在全部成功后推进`configuration_generation`；
- 不能原子应用的设备必须声明，失败时返回逐字段结果和`configuration_state=partial/unknown`；
- 未验证的部分应用不能冒充旧配置仍然有效；
- RunRecord记录实际使用的配置摘要、代次和设备session_epoch；
- Recipe保存期望配置，不保存厂商对象或只在当前机器成立的临时句柄。

## 8. 采集数据路径

```text
厂商回调线程
  → Adapter校验epoch/格式/时间
  → 有界Ingress队列或Host Buffer导入
  → R-BUFFER Production Pool
  → DataHeader + TriggerCorrelation + DeviceOrigin
  → Workflow DataPublicationPort
```

强制不变量：

- 厂商回调线程不得执行Workflow、压缩、磁盘I/O或阻塞等待Viewer；
- Adapter不得把厂商图像对象或指针发布到公共边界；
- 队列必须有界，并按已声明Profile处理满载：阻塞设备、丢弃最旧/最新、停止采集或Fault；
- 每次丢帧、重排或数据不完整都必须可观察，不能只在厂商日志中出现；
- 设备Buffer若不能安全转移所有权，Adapter在回调有效期内复制到Host Buffer；
- “零拷贝”是经过证明的优化，不是通过持有已归还厂商Buffer实现的未定义行为；
- Preview、Recording和隔离插件不得反向钉住Production Pool。

`DeviceOrigin`至少可关联Provider、device_instance_id、session_epoch、stream_id、sequence_id、configuration_generation和设备原始时间戳。平台时间与设备时间的转换遵守Data Contract，不因设备能力不足改变全局语义。

## 9. 触发、同步与时间

触发请求需要独立`trigger_id`，不得只靠帧序号猜测来源。Capability声明：

- 支持的软件/外部/编码器/定时触发类型；
- Arm确认层级；
- 是否能把帧与trigger_id或设备事件精确关联；
- 设备时钟、时间戳位置、分辨率、漂移与同步质量；
- 多设备是否共享硬件时钟/触发域。

无法精确关联时必须返回`correlation_quality`，不能伪造一一对应。多相机同步是显式同步Profile和ExecutionInputSet策略，不由“sequence_id相同”推导。

## 10. 工业I/O与外部动作

Digital Output、PLC写入、机器人目标和运动命令是外部副作用，使用：

```text
effect_id + deadline + requested_ack_level + payload
            ↓
transport / command_accepted / physical_effect / unknown
```

规则：

- 插件只报告能证明的确认层级；
- 发送后确认丢失且无法按effect_id回查时返回`unknown`；
- 无幂等或回查能力时不得盲目重发；
- Deadline到达不证明命令未外溢；取消只能说明平台停止等待，不能撤销已发生的物理动作；
- Actuation关键路径不得等待磁盘；RunRecord和Recording并行记录；
- 安全许可、软限位和动作范围检查不能替代控制器自身的安全与硬实时机制；
- Motion Profile只承诺高层命令和状态观察，不承诺插补周期或伺服闭环。

## 11. 隔离、线程与故障域

| 情形 | 默认建议 |
|---|---|
| 官方、经过压力验证的高吞吐相机Adapter | 可申请进程内 |
| 普通第三方设备或依赖冲突明显的SDK | 隔离Plugin Host |
| 需要厂商GUI/COM桌面会话的驱动 | 默认不进入Production；必须单独评审 |
| 跨进程高带宽采集 | 独立Staging/导出区；不能跨进程持有Production Lease |

线程与回调契约必须声明：回调线程来源、是否可重入、是否允许并发调用、停止时回调排空条件、析构前置条件。Host关闭顺序为：停止新请求 → 取消/截止在途操作 → 停止流 → 排空或失效回调 → 关闭设备 → 卸载插件。进程退出只能作为最后隔离手段，不能替代正常资源释放测试。

## 12. 诊断与现场运维

`qivision-devicectl`与Studio必须通过同一Runtime设备服务读取事实，不另建第二套厂商SDK路径。最小诊断面：

- Provider/插件版本、签名、目标平台与驱动/固件范围；
- 枚举与身份稳定性；
- 打开权限、占用者类型和连接状态；
- Capability及不可用原因；
- 参数快照与配置代次；
- 帧率、丢帧、队列水位、链路错误和时间同步质量；
- 最近状态转换、结构化错误及厂商原始码（仅作为诊断附加字段）；
- 有保护的单帧抓取、输入读取与非危险输出测试。

生产设备上的诊断默认只读。会改变参数、触发输出、复位或升级固件的操作必须具备权限、确认、审计和生产Session冲突检查。

## 13. 跨平台与部署

部署包锁定插件稳定ID、版本、内容哈希、目标RID、允许的驱动/固件范围和权限。部署前Capability Service检查：

- OS/CPU架构；
- 厂商运行库和驱动；
- 设备可达性与权限；
- 插件信任/签名/授权；
- Recipe要求的Capability和参数；
- 进程内或隔离执行资格。

Windows-only Adapter可以在Linux Studio离线项目中被描述，但不能发布为Linux可运行部署。Linux Runtime跨平台承诺的是平台契约与诊断行为，不是所有厂商驱动的可移植性。

## 14. Conformance与参考Adapter

首个真实Adapter之前先用三个无厂商依赖的测试实现：

1. `Replay Acquisition Provider`：确定性帧、触发关联、掉帧与断线注入；
2. `Mock Digital I/O Provider`：输入边沿、输出确认层级、unknown和幂等测试；
3. `Fault Injection Provider`：慢回调、重复回调、停止后回调、部分参数应用、重连换epoch。

真实相机Adapter和工业通信Adapter必须像第三方一样只依赖候选公开Profile与SDK，Runtime团队不得为它们增加私有后门。认证至少覆盖：资源泄漏、断线/重连、取消/超时、队列满、错误翻译、配置部分失败、旧epoch回调、动作确认丢失、进程崩溃和Windows/Linux能力矩阵。

## 15. 待评审决策

| ID | 推荐 | 评审目的 |
|---|---|---|
| HD-1 | 增加独立`R-DEVICE`责任模块 | 避免设备长期状态落入Workflow节点或Plugin Loader |
| HD-2 | 使用Capability组合而非设备类继承树 | 容纳相机+IO+触发等真实组合，降低ABI膨胀 |
| HD-3 | 统一`session_epoch`使重连前后句柄不可混用 | 防止旧回调/帧嫁接到新连接 |
| HD-4 | 参数应用显式表达atomic/partial/unknown | 不伪造事务能力 |
| HD-5 | 外部动作统一使用ExternalEffect确认语义 | 防止传输成功冒充物理成功 |
| HD-6 | `devicectl`只经Runtime设备服务诊断 | 避免两套设备状态与Linux现场缺口 |

以上决定批准后应分别落入模块边界、Plugin Contract Device/I/O Profile、Platform Protocol诊断服务和Conformance向量；本文件本身不直接冻结公共ABI。

## 16. 开发顺序

```text
批准Profile最小语义
  → Mock/Replay/Fault Provider与Conformance
  → R-DEVICE最小服务（目录/Session/参数/健康）
  → devicectl枚举/连接/抓帧/诊断
  → 首个真实2D相机Adapter
  → 首个工业I/O/PLC Adapter
  → 多设备同步、运动与伙伴认证扩展
```

该顺序让平台先验证公共边界，再接厂商SDK；不会让某个首发硬件反向定义平台。

