# QiVision 第三方插件体系设计

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | 架构设计草案 |
| 日期 | 2026-08-11 |
| 目标 | 支持第三方设备、控制卡、算法和工业集成，同时保护Runtime稳定性与ABI兼容性 |
| 数据边界 | [Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md) · [数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md) |

## 1. 决策结论

QiVision可以并且应该支持第三方插件，但不采用“任意DLL直接装进Production Runtime”的开放方式。

采用两条执行路径：

```text
官方/认证插件      可选择进程内执行，获得最低延迟
普通第三方插件     默认在独立 Plugin Host 进程执行，优先保证隔离
```

第一阶段先让QiVision自有设备和算法也走同一套插件契约，用真实插件验证SDK；协议稳定后再向认证合作伙伴开放。公共插件市场不进入首版。

需要严格区分三个SDK：

| SDK | 谁使用 | 作用 | 阶段 |
|---|---|---|---|
| Platform SDK | 设备厂、SI、客户HMI/上位机开发者 | 通过Platform Protocol控制Runtime、订阅结果与诊断 | C++/.NET在生产集成阶段正式交付 |
| Plugin SDK | 相机、控制卡、算法和集成插件开发者 | 向Runtime注册新能力 | 先黑盒验证，认证伙伴版本后续冻结1.0 |
| Algorithm SDK | 算法应用开发者 | 直接调用QiVision算法算子 | 现有C ABI继续演进 |

Platform SDK的提前交付不等于Plugin SDK必须同时对外冻结。前者是集成型目标客户的核心交付，后者会形成更重的ABI与供应链承诺，必须经过独立实现者测试。

## 2. 插件类型

| 插件类型 | 主要能力 | 示例 |
|---|---|---|
| Device Plugin | 发现、连接、配置、采集与硬件控制 | 2D相机、3D传感器、采集卡、运动控制卡、IO卡、光源 |
| Capability Plugin | 向工作流注册处理节点 | 定位、测量、OCR、Barcode、缺陷检测、点云、DNN |
| Integration Plugin | 连接生产系统 | PLC、机器人、MES、数据库、OPC UA、MQTT |
| Codec/Storage Plugin | 数据读写与归档 | 专有图像格式、点云格式、历史数据库 |
| Accelerator Plugin | 计算后端 | CUDA、TensorRT、OpenVINO、NPU供应商运行时 |

插件是安装、版本、授权和隔离单元；节点是工作流中的执行角色。一个插件可以注册零到多个设备类型和节点类型。

## 3. 控制卡插件如何接入

设备长期生命周期、Capability组合、Session/重连代次、配置事务、采集Buffer、触发关联、工业I/O确认和现场诊断的完整候选边界见[硬件集成层架构](./QiVision_硬件集成层架构_v0.1.md)与[Device & Industrial I/O Plugin Profile最小候选](./QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md)。本节保留插件体系层面的摘要，不能替代该Profile，也不意味着Profile已经批准。

第三方控制卡不应简单归为“相机插件”，而应按能力描述：

```text
Device Plugin
├── DigitalInput / DigitalOutput
├── Counter / Encoder
├── TriggerController
├── FrameGrabber
├── MotionAxis
├── MotionGroup
└── VendorDiagnostic
```

工作流中可以注册对应节点：

```text
WaitDigitalInput
SetDigitalOutput
ReadEncoder
ArmTrigger
AcquireFrame
MoveAbsolute
WaitMotionDone
```

### 3.1 安全和实时边界

QiVision工作流运行在Windows或通用Linux上，不能承诺硬实时。以下功能必须保留在PLC、运动控制器或控制卡固件中：

- 安全联锁和急停；
- 微秒级硬实时触发闭环；
- 高速轨迹插补；
- 伺服闭环；
- 超出操作系统调度能力的确定性IO。

QiVision负责下发高层命令、等待状态、协调视觉结果和记录诊断，不承担安全控制器职责。

### 3.2 外部副作用与确认语义

执行Digital Output、PLC写入、机器人目标下发等外部副作用的设备/Sink插件必须声明：

- 是否支持`effect_id/idempotency_key`去重；
- 是否能按effect ID查询目标状态；
- 返回确认属于`transport`、`command_accepted`还是`physical_effect`；
- 发送后确认丢失时允许查询、重试还是必须返回`unknown`；
- Deadline、取消边界及命令可能已经外溢后取消的真实含义。

插件不得把Socket写成功冒充设备动作完成，也不得在无幂等或回查能力时自行盲目重发。Runtime拥有`ExternalEffectRecord`、RunRecord和`RequiredEvidenceGapAfterActuation`策略；插件只报告可证明事实和能力，不能自行决定“Required Recording失败后继续生产”。

### 3.3 厂商SDK约束

每个控制卡插件必须声明：

- 支持的操作系统和CPU架构；
- 驱动与固件版本；
- 是否需要管理员/root权限；
- PCIe、USB、Ethernet等连接方式；
- 可否与厂商调试工具同时打开；
- 线程安全和回调线程规则；
- 驱动重连、复位和升级要求；
- 厂商运行库是否允许随产品再分发。

Linux Runtime存在不代表Windows-only控制卡自动获得Linux支持。部署包必须按照插件能力矩阵校验目标机。

## 4. 第三方算法插件如何接入

算法插件通过 `Capability Plugin` 注册节点描述和执行入口：

```text
Algorithm Plugin
├── NodeDescriptor
│   ├── NodeTypeId + Version
│   ├── Input/Output Port Schema
│   ├── Parameter Schema
│   ├── Thread Safety
│   ├── CPU/GPU/Memory Requirements
│   └── Cancellation/Timeout Support
└── Execute Entry
```

典型插件包括：

- 第三方传统2D算法；
- OCR和Barcode引擎；
- 第三方3D匹配、点云处理；
- DNN推理引擎和自定义模型节点；
- 客户自己的缺陷检测算法。

算法插件消费QiVision平台数据句柄，不直接依赖WPF对象、厂商相机对象或Runtime内部C++类。

## 5. 信任等级

| 等级 | 来源 | 默认执行方式 | 支持责任 |
|---|---|---|---|
| Built-in | QiVision官方 | 进程内 | QiVision完整支持 |
| Certified | 审核通过的合作伙伴 | 进程内或隔离Host | QiVision与伙伴联合支持 |
| Private | 客户/集成商私有插件 | 隔离Host | 按项目合同支持 |
| Unverified | 未认证插件 | 默认禁止；开发模式可隔离加载 | QiVision不保证生产稳定性 |

Production Runtime默认只允许Built-in和已签名Certified/Private插件。开发模式可以放宽，但必须明确显示“不受信任”状态。

## 6. 执行隔离模型

```plantuml
@startuml
' UML 2.0 component diagram
title 6. 执行隔离模型
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "Production Runtime" as R
component "Built-in / Certified\nIn-process Plugin" as B
R --> B
component "QiVisionPluginHost" as H
R <--> H : Plugin Protocol
component "Third-party Plugin" as T
H --> T
R <--> H : Shared Buffers
@enduml
```

### 6.1 进程内插件

适用于：

- QiVision官方插件；
- 经过ABI、压力、泄漏和异常测试的认证插件；
- 对延迟和数据吞吐有明确要求的算法；
- 厂商SDK无法跨进程使用的特殊设备。

风险：插件崩溃、死锁、堆损坏和依赖冲突会影响Runtime。因此必须通过认证，不把它作为普通第三方默认模式。

### 6.2 隔离Plugin Host

适用于：

- 客户自定义算法；
- 合作伙伴早期版本；
- 依赖冲突明显的厂商SDK；
- .NET、Python或其他非C++扩展；
- 稳定性优先于极限延迟的节点。

隔离Host提供：

- 独立进程和资源限制；
- 心跳、超时、取消和强制终止；
- 崩溃自动隔离和诊断包；
- 按插件或插件组划分进程；
- 共享内存传输图像、深度图和点云；
- 结构化日志与指标转发；
- 权限和文件/网络访问控制。

插件崩溃后Runtime根据节点策略决定失败、重试、重启Host或切换备用流程，不能假装本次检测成功。

## 7. 公共ABI设计

公开插件边界使用C ABI函数表，不使用C++虚函数ABI：

```c
typedef struct qvp_host_api_v1 qvp_host_api_v1;
typedef struct qvp_plugin_api_v1 qvp_plugin_api_v1;

QVP_EXPORT qvp_status qvp_plugin_query(
    uint32_t requested_abi_major,
    const qvp_host_api_v1* host,
    qvp_plugin_api_v1* plugin);
```

规则：

1. 使用不透明句柄，不暴露C++对象布局；
2. ABI结构包含 `struct_size`，允许同Major追加字段；
3. 字符串使用UTF-8指针和显式长度；
4. 数组、图像和点云使用平台Buffer Handle；
5. C++异常不得越过ABI；
6. 内存通过Host Allocator或显式释放函数管理；
7. 回调声明线程、重入和生命周期规则；
8. 所有调用返回结构化状态码；
9. Host API与Plugin API分别版本化；
10. 禁止在公共ABI中使用STL、Qt、WPF、COM私有对象。

数据生命周期附加约束：插件只能在声明的 View/Lease 作用域内访问 Buffer，不能把 `buffer_handle` 持久化；输出在 Publish 后不可修改；插件若需要长期保存大载荷，必须通过受权 Artifact/Recording 能力交还平台，不得直接写入 Artifact Store 私有目录或数据库。隔离插件默认从独立Plugin Staging/会话专属共享区取数，不得跨进程钉住Production Pool。若认证插件确需跨进程零拷贝，Lease必须绑定holder进程/会话、Deadline和存活证据；心跳超时只进入suspect/隔离，确认进程死亡或被终止且映射关闭后才能推进generation并复用。不能确认时必须隔离该内存并熔断/重启Host，禁止冒险回收。

进程内C ABI和隔离Plugin Protocol应共享相同的语义模型，但不必强行使用相同的二进制表示。

## 8. 插件生命周期

```plantuml
@startuml
' UML 2.0 state machine
title 8. 插件生命周期
hide empty description
skinparam shadowing false
[*] --> Discovered
Discovered --> Validated
Validated --> Loaded
Loaded --> Initialized
Initialized --> Ready
Ready --> Running
Running --> Ready
Ready --> Stopping
Stopping --> Unloaded
Running --> Faulted
Faulted --> Quarantined
Quarantined --> Loaded: operator reset / policy retry
@enduml
```

插件必须支持：

- 描述与能力查询；
- 初始化和配置；
- 启动、停止和销毁；
- 取消和超时；
- 健康检查；
- 资源释放；
- 可诊断的故障状态。

第一阶段不支持生产运行时热升级。更新插件需要停止相关Job、卸载或重启Host，并重新完成兼容与能力检查。

## 9. 插件包格式

```text
com.vendor.plugin-name.qvpplugin/
├── plugin.json
├── bin/
│   ├── win-x64/
│   ├── linux-x64/
│   └── linux-arm64/
├── schemas/
│   ├── nodes.json
│   └── devices.json
├── resources/
├── licenses/
├── symbols/              可选的诊断符号
└── signature.json
```

`plugin.json`至少包含：

```json
{
  "id": "com.vendor.motion-card",
  "version": "1.2.0",
  "vendor": "Vendor Name",
  "hostApi": { "major": 1, "minMinor": 2 },
  "platforms": ["win-x64", "linux-x64"],
  "execution": ["isolated", "inProcessCertified"],
  "capabilities": ["device.motion", "device.digital-io"],
  "permissions": ["device.pcie", "network.local"],
  "dependencies": [],
  "licenseFeatures": ["partner.motion-card"]
}
```

## 10. 版本兼容

| 对象 | 规则 |
|---|---|
| Plugin Host API | 同Major向后兼容；Host Minor ≥ 插件要求的最小Minor |
| 插件版本 | 遵循语义版本；节点行为破坏性变化必须升Major或注册新NodeType |
| NodeType版本 | 项目锁定类型与版本范围；迁移必须显式执行 |
| Parameter Schema | 新增可选参数可升Minor；删除/改语义必须升Major |
| 数据契约 | 同Major只允许兼容扩展 |
| 厂商驱动 | 由插件Manifest声明测试与允许范围 |

项目部署包记录精确插件版本和内容哈希。是否允许补丁版本替换由部署策略决定，不能由目录中“碰巧存在的DLL”决定。

## 11. 数据与性能

### 11.1 进程内

- 使用Buffer Handle和只读View；
- 支持Host缓冲池；
- 插件不得长期持有已过期帧；
- GPU资源通过明确的Backend接口协商；
- 不允许每个节点随意复制完整图像。

### 11.2 跨进程

- 控制消息只传描述符；
- 图像、深度图和点云通过共享内存；
- 远程插件默认只支持压缩或分块数据流；
- 每个请求具备大小、时间和资源预算；
- 超出预算由调度器取消或隔离。

插件描述必须声明 `threadSafe`、`reentrant`、`maxConcurrency`、`memoryEstimate`、`gpuRequirement` 和 `supportsCancellation`，供调度器决策。

## 12. 安全、授权与供应链

Production Runtime加载前检查：

- 包签名和文件哈希；
- 发布者和信任等级；
- Host API与平台兼容性；
- 插件许可证Feature；
- 权限清单；
- 依赖库和已知冲突；
- 是否允许进程内执行；
- 证书过期与撤销状态。

插件SDK和市场不能替第三方解决厂商SDK再分发权。每个设备插件必须提供第三方许可证清单，并明确驱动是否由用户单独安装。

## 13. 认证测试

进入Certified等级至少通过：

1. ABI兼容和版本协商；
2. 安装、升级、卸载和回滚；
3. 24～72小时压力运行；
4. 内存、句柄、线程和GPU资源泄漏；
5. 断线、设备掉电、驱动异常和重连；
6. 取消、超时和Runtime关闭；
7. 非法输入、损坏模型和资源耗尽；
8. 多实例和并发声明；
9. Windows/Linux平台矩阵；
10. 结构化日志和诊断包；
11. 第三方许可证与再分发检查；
12. 若申请进程内执行，增加崩溃、死锁和堆破坏专项审核。
13. **独立实现者测试**：实现者不能读取Runtime私有源码，只能使用候选SDK、示例和文档；Runtime团队不得为该插件增加专用后门。

## 14. Studio中的插件体验

Studio不直接加载第三方原生插件。它通过Runtime获取：

- 插件名称、厂商、版本、签名和信任等级；
- 可用节点、端口和Parameter Schema；
- 支持平台与目标机可用性；
- 缺少驱动、许可证或GPU的原因；
- 隔离/进程内执行模式；
- 诊断和帮助入口。

工具箱可以显示目标机能力状态：

```text
✓ 可用
△ 本机可编辑，目标机缺少插件
△ 需要许可证
△ 仅Windows目标
✕ Host API不兼容
✕ 插件签名无效
```

项目允许在离线状态编辑缺失插件节点，但不能发布为可运行部署包。

## 15. 开放阶段

### 阶段1：内部插件体系

- QiVision自有算法、相机和PLC适配器使用统一Manifest与SPI；
- 提供一个与Runtime私有头文件物理隔离的黑盒示例插件工程；
- 由未参与Runtime实现的工程师仅凭候选公开头文件和文档完成插件；
- API仍可调整；
- 不对外承诺兼容。

### 阶段2：认证合作伙伴SDK

- 独立实现者测试和兼容性测试通过后，才冻结Plugin Host API 1.0；
- 提供C/C++头文件、示例、验证器和打包工具；
- 默认隔离Host；
- 建立签名与认证流程。

### 阶段3：客户私有插件

- 支持客户在项目内分发私有插件；
- 提供CI兼容检查；
- 明确支持责任和诊断边界。

### 阶段4：公共生态

- 是否建设插件市场根据真实商业需求决定；
- 增加撤销、漏洞公告、评分、审核和供应链治理；
- 不作为首版平台目标。

## 16. 第一版最小实现

第一版不必完整开放第三方SDK，但应实现不会堵死未来的骨架：

- 插件Manifest与稳定ID；
- 三类插件注册模型；
- 操作系统/架构/版本/授权能力检查；
- 插件生命周期与结构化错误；
- 官方插件先使用同一契约；
- Runtime不依赖Studio类型；
- 为隔离Plugin Host预留Buffer Handle和协议语义；
- 不承诺热升级和公共市场。

## 17. 验收原则

1. 第三方算法节点无需修改Runtime Core即可注册；
2. 第三方控制卡通过Device Plugin注册能力和节点，不进入Studio进程；
3. Windows-only插件不会被部署到Linux目标机；
4. 隔离插件崩溃不会导致Production Runtime进程退出；
5. 插件不接触WPF对象和Runtime私有C++对象；
6. 项目记录插件稳定ID和版本，不记录本机绝对DLL路径；
7. 缺少插件时项目仍可离线查看，但不能误发布；
8. 安全联锁和硬实时闭环不由通用工作流插件承担。
