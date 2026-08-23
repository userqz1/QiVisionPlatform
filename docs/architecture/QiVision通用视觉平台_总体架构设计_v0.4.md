# QiVision 通用视觉平台总体架构设计

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.4 |
| 状态 | **Platform Core（共享运行底座）架构基线**；最高产品/架构主干见 [QiVision PEP 总体架构 v1.0](../pep/QiVision_PEP_总体架构_v1.0.md) |
| 日期 | 2026-08-12 |
| 取代 | **v0.2 与 v0.3 全部内容**。v0.2 的领域模型与 v0.3 的技术决策已合并至本文，二者转为历史版本 |
| 详细子文档 | [Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md) · [Workflow Contract Gate A快照](./QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md) · [Project/Recipe Contract Gate A快照](./QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md) · [Platform Protocol Gate A快照](./QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md) · [数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md) · [WPF Studio 与 C++ Runtime 技术方案](./QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md) · [3D Viewer 架构与验证方案](./QiVision_3D_Viewer架构与验证方案_v0.1.md) · [第三方插件体系设计](./QiVision第三方插件体系设计_v0.1.md) · [模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md) · [商业平台跨平台策略调研](./商业工业视觉平台_跨平台策略调研_v0.1.md) |
| 产品定位 | 面向工业 2D/3D 视觉应用的开发、调试、部署与生产运行平台 |

> **定位说明**：本文档仍是 Platform Core 的运行平台权威，其契约、模块和已批准决策不因 PEP 迁移而改变。QiVision 的母产品层级、Forge、Workbench 和产品派生见 [PEP 文档集](../pep/README.md)。

---

## 0. 一句话定位

**平台不实现算法，也不实现相机协议。它把设备、算法能力、流程、配方、工业通信和界面连接成一个可开发、可部署、可维护的产品。**

QiVision 是**横向工业视觉应用平台**，不是某一种产品的检测方案。它的核心客户是使用平台构建和交付视觉应用的人，而不是被检测产品本身。

| 客户层 | 角色 | QiVision 对其提供的核心价值 |
|---|---|---|
| **第一目标客户** | 自动化设备厂 / OEM、视觉系统集成商 / SI | Studio、Runtime、Platform SDK、设备与算法插件，用同一平台交付不同非标项目 |
| **第二目标客户** | 制造企业内部视觉与自动化团队 | 自主开发、部署、维护和扩展视觉应用 |
| 最终用户 | 产线操作员、设备维护人员 | Operator Console、报警、配方、结果与诊断工具 |
| 生态伙伴 | 相机、控制卡、算法与工业软件厂商 | Plugin SDK、认证与能力接入 |

**通用平台与非标项目的边界**：客户差异只能进入 Project、Recipe、插件、模板和Operator配置；不得进入 Runtime Core、Platform Protocol、数据契约和工作流执行语义。

| 平台负责 | 平台不负责 |
|---|---|
| 项目、流程、配方、资源、部署管理 | 把算法实现写进 Studio |
| 2D 相机、3D 传感器、光源、IO 的统一接入 | 把厂商相机 SDK 类型当作平台数据类型 |
| 视觉、逻辑、通信能力的节点化封装 | 把设备通信与 PLC/MES 通信混成一个通信层 |
| 流程校验、调度、执行、取消、超时、异常恢复 | 用文件作为实时模块之间的数据接口 |
| Studio 开发调试 + 无界面生产 Runtime | 安全联锁、急停、伺服闭环、硬实时轨迹插补 |
| PLC、Robot、MES、数据库集成 | 首版不建设公共插件市场 |
| 日志、指标、录制回放、授权、版本、诊断 | |

### 明确不做

1. 不做某一种电池、连接器、手机或零件的开箱即用检测软件；
2. 不替代 PLC、运动控制器或设备安全控制系统；
3. 不承担急停、安全联锁、伺服闭环和硬实时轨迹控制；
4. 不演变为 MES、SCADA 或通用数据中台；
5. 不因单一客户项目修改平台内核，客户特性必须通过项目、配方、插件或上层应用实现。

---

## 1. 已确定的产品决策

| # | 决策 |
|---|---|
| 1 | **Studio 只正式支持 Windows 桌面**，使用 C# / .NET / WPF |
| 2 | **Runtime 跨平台**：Windows x64、Linux x64，后续 Linux ARM64 / Jetson，使用 C++17/20 |
| 3 | **Runtime、算法、设备插件不依赖 WPF，不依赖 Studio** |
| 4 | **Studio 与 Runtime 始终是独立进程**，通过正式 Platform Protocol 通信 |
| 5 | **Operator 优先 Web HMI**；确有本地设备界面需求时再增加专用 HMI |
| 6 | **现有 QiVision C ABI 保留并继续稳定化**，作为多语言绑定基础 |
| 7 | **Studio 不实现第二套工作流执行引擎** |
| 8 | **普通第三方插件默认隔离进程执行**；首版不开放公共插件市场 |
| 9 | **Platform SDK 是核心产品能力，不是后期附赠**；内部 Platform Client 从阶段 A 建设，C++/.NET 正式 SDK 在生产集成阶段交付 |
| 10 | **阶段以可演示的端到端参考应用验收**；参考应用验证平台，但其行业逻辑不得进入平台内核 |

> **Windows 负责高效率开发，C++ Runtime 负责跨平台生产运行，契约负责连接二者。**

选择 WPF 的代价是完整 Studio 不具备 Linux 桌面版本，该限制已被产品决策接受。行业参照见[跨平台策略调研](./商业工业视觉平台_跨平台策略调研_v0.1.md)——MVTec 自家的 MERLIC 即为「算法跨平台、Creator/Designer 仅 Windows」的先例。

### 1.1 全栈导航图

```plantuml
@startuml
' UML 2.0 component diagram
title 1.1 全栈导航图
skinparam shadowing false
skinparam componentStyle uml2
component "表现层：Studio · Operator · 客户应用" as UI
component "Platform Protocol：控制 / 服务面" as PROTO
component "公开数据面：共享内存 FrameDescriptor · 远程预览" as DPLANE
component "Runtime Core：应用服务 · 工作流 · 基础内核" as CORE
component "适配器与插件层：Device · Algorithm · Integration" as EXT
component "外部世界：相机 · PLC · 机器人 · 算法库" as WORLD

UI --> PROTO : 控制流下行：启停 · 触发 · 参数 · 取消
PROTO --> CORE
CORE --> PROTO : 控制流上行：状态 · 异常 · 超时 · 事件
PROTO --> UI
CORE --> DPLANE : 数据流：MB ~ 百 MB · 由 Runtime 发布
DPLANE --> UI
CORE --> EXT
EXT --> WORLD

UI ..> EXT : <<forbidden>> 🔴 禁止直连（决策 1-8、§16）
UI ..> WORLD : <<forbidden>> 🔴 禁止直连（决策 1-8、§16）
@enduml
```

> **箭头语义**　本图的实线是**运行期流向，不是构建依赖**。控制流是双向的，因此画成两条独立通路：下行是启停、触发、参数、取消，上行是状态、异常、超时与事件，两个方向都只经 Platform Protocol。数据流是单向的，方向即发布方向：**由 Runtime 发布，经公开数据面到达表现层**，与 §8.1 的 `Runtime → 共享内存 / 远程数据面 → 客户端` 一致，表现层不向数据面推送大块载荷。虚线是本文档明令禁止的方向，不是一种依赖。
>
> **阅读说明**　本图是全栈导航摘要，只用于建立一条主干印象：**表现层有且只有两条公开通路，两条都终止于 Runtime 拥有的服务，都不把适配器、厂商对象或算法私有类型暴露给 UI。**
>
> 两条通路不可互相替代：Platform Protocol 承载控制/服务面，公开数据面承载 Image2D / DepthMap / PointCloud 等大块载荷。**两者的内容、量级、本机与远程传输手段以 §8 表格为准，运行期方向以 §8.1 为准**，本图不重复；预览负载不得回流进控制协议。**层与进程的规范性映射以 §3 的图和表为准**；产品职责以 §4 表格为准；依赖禁令以 §16 为准。

---

## 2. 主线：一次检测是怎么跑完的

理解这个平台，不要先看分层图，先看这条主线。所有分层与进程切分的存在意义都是支撑它。

```plantuml
@startuml
' UML 2.0 sequence diagram
title 2. 主线：一次检测是怎么跑完的
hide footbox
skinparam shadowing false
autonumber
participant "PLC / 触发源" as PLC
participant "Integration Plugin" as INT
participant "Job 状态机" as JOB
participant "Workflow Engine" as WF
participant "Runtime应用服务" as APP
participant "Device Plugin" as DEV
participant "Algorithm Adapter" as ALG
participant "RunRecord Store" as REC

PLC->>INT: 触发信号
INT->>JOB: 触发事件（控制流·小数据）
JOB->>WF: 启动一次 Inspection Pipeline\n（携带当前 Recipe 快照）
WF->>DEV: Source 节点 · 采集
DEV-->>WF: ImageHandle / DepthMapHandle\n（缓冲池·有界复制可观测）
WF->>ALG: Process 节点 · 定位 / 测量 / OCR
ALG-->>WF: Pose2D · MeasurementResult
WF->>WF: Logic 节点 · OK / NG 判定
WF->>INT: Sink 节点 · 输出结果
INT->>PLC: OK/NG + 坐标
WF-->>APP: Run/Node事实 · DataRefs · lineage
APP->>REC: 追加并封口RunRecord（引用·耗时·状态）
WF-->>JOB: 完成 / 失败 / 超时
JOB-->>PLC: 周期结束，等待下次触发
@enduml
```

三个直接推论：

1. **触发走控制流，图像走数据流** —— 触发事件几十字节，图像几十 MB，绝不能走同一条通道。
2. **Recipe 在流程启动时快照** —— 运行中途改参数不影响本次结果，否则现场问题无法复现。
3. **RunRecord 存引用不存大数据** —— 记录里放 DataRef/ArtifactRef、节点耗时和保留状态，不把图像塞进数据库；没有持久化载荷时必须明确 `not-retained`。

**这条主线整条运行在 Runtime 进程内。** Studio 不在其中——它只是这条线的观察者与编辑者。

---

## 3. 六层逻辑结构 与 进程/产品的映射

**层是逻辑结构，进程是部署结构，两者正交。** 分成独立进程之后六层并未消失，只是分布到了不同产品里：

```plantuml
@startuml
' UML 2.0 deployment diagram
title 3. 六层逻辑结构 与 进程/产品的映射
skinparam shadowing false
skinparam componentStyle uml2
node "Studio 进程 · C# / WPF / Windows" as SP {
  component "① 表现层\n画布 · 属性 · Viewer · Dock" as L1S
}
node "浏览器" as WEB {
  component "① 表现层\nOperator Web HMI" as L1H
}
node "Runtime 进程 · C++ / Windows + Linux" as RP {
  component "② 应用服务层\nProject · Recipe · Job · RunRecord · Artifact · Recording · Audit" as L2
  component "③ 运行时层\nWorkflow Engine · Scheduler · Context · Data Bus" as L3
  component "④ 能力插件层\nSource · Process · Logic · Control · Sink 节点" as L4
  component "⑤ 适配器层\nDevice · Algorithm · Integration Adapter" as L5
  component "⑥ 基础内核层\nContracts · Plugin SPI · Buffer · Log · License" as L6
}
node "Plugin Host 进程（隔离插件）" as PH {
  component "④ 第三方能力插件" as L4X
}
L1S --> L2 : Platform Protocol
L1H --> L2 : HTTPS / WebSocket
L2 --> L3
L3 --> L4
L4 --> L5
L4 <--> L4X : Plugin Protocol + 共享内存
L3 ..> L6
L4 ..> L6
L5 ..> L6
@enduml
```

| 层 | 只回答一个问题 | 落在哪 | 边界（明确不做） |
|---|---|---|---|
| ① 表现层 | 人怎么用 | Studio / Web HMI / 客户应用 | 不直接调厂商 SDK、算法 DLL、PLC 驱动 |
| ② 应用服务层 | 业务怎么组织 | Runtime | **不执行算法**，只做用例编排、权限、事务、版本、持久化 |
| ③ 运行时层 | 流程怎么执行 | Runtime | 不依赖任何具体设备与具体算法库 |
| ④ 能力插件层 | 能力怎么注册 | Runtime 进程内 或 隔离 Plugin Host | 不拥有平台项目状态与 UI 状态 |
| ⑤ 适配器层 | 外部世界怎么进来 | Runtime | 只做类型转换与生命周期桥接，不含项目/配方/流程语义 |
| ⑥ 基础内核层 | 大家共享什么 | Runtime + 契约仓 | 稳定叶子，不反向依赖任何上层 |

**② 与 ③ 的边界最容易糊。** 判断方法：断电重启后还需要存在的归应用服务层（Project、Recipe、RunRecord）；只在本次运行期间存在的归运行时层（ExecutionContext、取消令牌、临时缓冲）。

---

## 4. 产品组成与职责

```plantuml
@startuml
' UML 2.0 component diagram
title 4. 产品组成与职责
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "QiVision Studio\nC# · WPF · Windows" as S
component "Platform Protocol" as API
S --> API : 编辑 · 调试 · 发布 · 远程监控
component "QiVision Operator\nWeb HMI" as O
O --> API : 生产操作与监控
component "客户应用\nC++ / C# / Python" as C
C --> API : Platform SDK
component "qivision-devicectl\n跨平台 CLI" as DC
DC --> API : 设备诊断
component "QiVision Runtime\nC++ Headless" as R
API --> R
component "Workflow Engine" as E
R --> E
component "Algorithm Adapter" as A
component "现有 QiVision C ABI" as Q
E --> A
A --> Q
component "Device Plugins" as D
E --> D
component "PLC / Robot / MES Plugins" as I
E --> I
@enduml
```

| 产品 | 主要用户 | 职责 | 不负责 |
|---|---|---|---|
| QiVision Studio | 视觉工程师 | 项目编辑、流程画布、参数配置、调试、回放、部署、远程诊断 | 长期生产执行、直接管理厂商 SDK 对象 |
| QiVision Runtime | 生产设备 | 采集、调度、算法执行、通信、状态机、恢复、记录 | 工程编辑界面 |
| QiVision Operator | 产线操作员 | 启停、配方切换、结果、报警、统计 | 修改工作流结构 |
| `qivision-devicectl` | 现场维护 | 跨平台设备枚举、连接、抓帧、网络检查 | 视觉流程设计 |
| Platform SDK | 客户开发者 | 集成客户HMI/上位机，控制Runtime、查询状态、订阅结果与诊断 | 暴露内部C++对象模型、定义插件ABI |
| Algorithm SDK | 算法开发者 | 2D/3D/OCR/Barcode/DNN 算法调用 | 项目、设备与生产运行管理 |

> **`qivision-devicectl` 是刻意保留的跨平台能力**：Studio 仅 Windows，若无该 CLI，Linux 生产机上将没有任何设备诊断手段，现场必须携带 Windows 笔记本。

---

## 5. 支持平台矩阵

| 组件 | Windows x64 | Linux x64 | Linux ARM64 |
|---|---:|---:|---:|
| Studio | 第一阶段支持 | 不承诺 | 不支持 |
| Runtime | 第一阶段支持 | 第一/第二阶段支持 | 后续支持 |
| `qivision-devicectl` | 支持 | 支持 | 后续支持 |
| Operator | 浏览器 | 浏览器 | 浏览器 |
| Platform SDK（C++/.NET） | 生产集成阶段支持 | 生产集成阶段支持 | 后续支持 |
| Platform SDK（C/Python） | 按集成需求提供 | 按集成需求提供 | 后续支持 |
| Algorithm SDK | 支持 | 计划支持 | 后续支持 |
| 设备插件 | 按插件声明 | 按插件声明 | 按插件声明 |

**跨平台承诺的对象是契约，不是二进制**：项目格式、数据与坐标系契约、工作流语义、Platform Protocol、插件描述与能力发现、算法 ABI 行为规范。跨平台不代表同一个二进制运行在所有系统，也不代表所有设备插件在所有平台可用。

### 5.1 产品与进程部署导航图

```plantuml
@startuml
' UML 2.0 deployment diagram
title 5.1 产品与进程部署导航图
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
node "Windows 工程机" as WIN {
  component "Studio（WPF）" as STUDIO
  component "Debug Runtime：Studio 子进程" as DEBUGRT
}
node "生产机：Windows 或 Linux" as TARGET {
  component "HMI Service（Operator Gateway）" as HMISVC
  component "Production Runtime：服务 / 守护进程" as PRODRT
  component "设备与集成插件：按插件声明平台" as PLUGINS
  component "qivision-devicectl" as DEVCTL
}
component "Operator 浏览器：任意平台" as BROWSER
component "客户应用 + Platform SDK" as CUSTAPP

STUDIO --> DEBUGRT
STUDIO --> PRODRT : Platform Protocol
BROWSER --> HMISVC : HTTPS / WebSocket
HMISVC --> PRODRT
CUSTAPP --> PRODRT : Platform Protocol
DEVCTL --> PRODRT
PRODRT --> PLUGINS
@enduml
```

> **阅读说明**　本图是部署形态的导航摘要：Studio 只在 Windows，Runtime 与 `devicectl` 跨平台，客户应用经 Platform SDK 接入。
>
> **Operator 浏览器不是 Runtime 协议直连客户端。** 它经 HMI Service 接入，与 §6 进程架构图一致；该服务承担认证、授权、审计与会话边界，在《模块边界与依赖规则》中登记为 `O-GATEWAY`，Web HMI 登记为 `O-WEB`。本图不表达该边界内部的会话或权限模型。**各组件的平台支持阶段以上方表格为准**（表中区分「第一阶段支持」「生产集成阶段支持」「不承诺」「后续支持」，本图不重复这些限定）。两种 Runtime 宿主的差别见 §6。

---

## 6. 进程架构：两种 Runtime 宿主

**Debug Runtime 与 Production Runtime 共享同一 Runtime Core 与同一 Platform Protocol，只是宿主形态与生命周期不同。**

| | Debug Runtime | Production Runtime |
|---|---|---|
| 形态 | Studio 启动的子进程 | Windows Service / Linux daemon |
| 生命周期 | 随调试会话结束 | 独立于 Studio |
| 启动方 | Studio | 系统服务管理器 / 自动启动 |
| Studio 关闭时 | 按会话策略终止 | 不受影响，继续生产运行 |
| 崩溃影响 | 不得带崩 Studio；Studio 收集转储并可重启会话 | 由看门狗与恢复策略处理 |

```plantuml
@startuml
' UML 2.0 deployment diagram
title 6. 进程架构：两种 Runtime 宿主
skinparam shadowing false
skinparam componentStyle uml2
node "开发机 · Windows" as DEV {
  component "QiVisionStudio.exe" as ST
  component "Debug Runtime\n子进程" as DR
  ST <--> DR : 控制协议
  component "共享内存预览" as SM
  ST <--> SM : FrameDescriptor
  DR --> SM
}
node "生产机 · Windows / Linux" as PROD {
  component "Production Runtime\n服务 / 守护进程" as PR
  component "相机 · PLC · 机器人" as DEVS
  PR --> DEVS
  component "HMI Service" as HMI
  HMI --> PR
}
ST --> PR : 发布 .qvpkg / 远程调试
component "Operator 浏览器" as BR
BR --> HMI : HTTPS / WebSocket
@enduml
```

生产设备可以只安装 Runtime、所需插件与部署包，**不安装 Studio 与 .NET Desktop Runtime**。

### 6.1 两种宿主的生命周期对照图

```plantuml
@startuml
' UML 2.0 state machine
title 6.1 两种宿主的生命周期对照图
hide empty description
skinparam shadowing false
left to right direction
state "Debug Runtime" as D {
[*] --> D_Started : "Studio 启动子进程"
D_Started --> D_Session : "调试会话进行中"
D_Session --> D_Ended : "会话结束，按会话策略终止"
D_Session --> D_Crashed : "崩溃：不得带崩 Studio"
D_Crashed --> D_Started : "Studio 收集转储后可重启会话"
D_Ended --> [*]
}
state "Production Runtime" as P {
[*] --> P_Started : "服务管理器 / 自动启动"
P_Started --> P_Running : "生产运行"
P_Running --> P_Running : "Studio 关闭：不受影响"
P_Running --> P_Recover : "崩溃：看门狗与恢复策略"
P_Recover --> P_Running
}
@enduml
```

> **阅读说明**　本图是上方对照表的导航摘要，只表达「谁启动、Studio 关闭时如何、崩溃后如何」三点差别。**规范性结论以上方表格为准**。两者共享同一 Runtime Core 与同一 Platform Protocol，本图刻意不重复该事实的实现细节。

---

## 7. 插件是装载单位，节点是执行角色

这是两个**正交维度**，不要读成同一层分类。插件是可安装、可授权、可版本化的打包单位；节点是流程画布上的一个框。一个插件注册 0..N 个节点。

| 插件类型 | 主要能力 | 通常注册的节点 |
|---|---|---|
| Device Plugin | 发现、连接、配置、采集、硬件控制 | Source（采集）；Sink（光源/IO 输出） |
| Capability Plugin | 向工作流注册处理节点 | Process、Logic |
| Integration Plugin | 连接生产系统 | Sink（PLC/MES 输出）；Source（PLC 触发） |
| Codec / Storage Plugin | 数据读写与归档 | Source、Sink |
| Accelerator Plugin | 计算后端（CUDA/TensorRT/OpenVINO/NPU） | 不注册节点，供 Capability Plugin 协商使用 |

五类节点的执行角色：

| 节点类型 | 作用 | 谁提供 |
|---|---|---|
| Source | 产生数据 | 插件 |
| Process | 处理数据 | 插件 |
| Logic | 判断与组合 | 插件 / 平台内置 |
| **Control** | **流程控制：重试、并行、子流程、分支** | **仅平台内置** |
| Sink | 消费与输出 | 插件 |

> **Control 的边界必须写清，否则会被误用。** 「Control 仅平台内置」约束的是**流程控制语义**（重试、并行、子流程、循环）——这些若由插件提供，调度器将无法推理流程拓扑与取消传播。
> 而设备类等待节点（`WaitDigitalInput`、`WaitMotionDone`、`ArmTrigger`）虽然名字像控制，**语义上属于 Source/Process**：它们等待的是外部世界的状态，不改变流程拓扑。这类节点由 Device Plugin 提供是正确的。
> 判据：**改变流程走向的是 Control（平台内置）；等待或驱动外部设备的是 Source/Process（插件提供）。**

统一节点契约：

```cpp
class INode {
public:
    virtual NodeDescriptor Describe() const = 0;
    virtual Status Configure(const ParameterSet& parameters) = 0;
    virtual Status Execute(
        ExecutionContext& context,
        const InputSet&   inputs,
        OutputSet&        outputs) = 0;
};
```

`NodeDescriptor` 至少描述：节点 ID、名称、分类、版本、输入/输出端口、参数 Schema、`threadSafe`、`reentrant`、`maxConcurrency`、`memoryEstimate`、`gpuRequirement`、`supportsCancellation`。

**工作流引擎只认识 `INode` 与端口类型**，因此 2D 与 3D 节点可以在同一张流程图上共存，引擎不需要知道谁是 2D 谁是 3D。

信任分级、隔离模型、插件 ABI、认证测试与开放阶段详见[第三方插件体系设计](./QiVision第三方插件体系设计_v0.1.md)。核心原则：**官方与认证插件可进程内执行，普通第三方默认隔离 Plugin Host；安全联锁与硬实时闭环永不由通用工作流插件承担。**

---

## 8. 两种流量必须分开

| | 控制流 | 数据流 |
|---|---|---|
| 内容 | 启动、停止、触发、参数、状态、异常、取消、超时 | Image2D、DepthMap、PointCloud、Mask、Tensor |
| 量级 | 字节 ~ KB | MB ~ 百 MB |
| 本机传输 | Platform Protocol 消息 | **共享内存环形缓冲 + FrameDescriptor** |
| 远程传输 | 认证加密通道 | 压缩、裁剪、降采样、按需订阅 |

`FrameDescriptor` 至少包含：共享内存区域 ID 与代次、帧序号与时间戳、数据类型/宽/高/通道/步长、像素格式或点字段布局、坐标系与单位、有效期与释放确认语义。

**🔴 热路径禁止文件中转**：不允许「相机采集 → 存 BMP → 算法读 BMP」或「算法输出 → 存 PLY → 显示读 PLY」。一旦以文件为接口，实时流、有界复制优化与多相机融合会同时堵死。

**🔴 禁止默认把每帧完整图像复制为托管数组**。托管侧持有句柄与受控作用域内的只读视图。

### 8.1 控制流与数据流分离导航图

```plantuml
@startuml
' UML 2.0 component diagram
title 8.1 控制流与数据流分离导航图
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "Studio · Operator · 客户应用" as CLIENT
component "Runtime" as RT
component "共享内存 + FrameDescriptor" as SHM
component "远程数据面：压缩 · 裁剪 · 降采样 · 按需订阅" as REMOTE
component "文件中转（BMP / PLY）" as FILE

CLIENT --> RT : 控制流：字节 ~ KB\n启动 · 停止 · 触发 · 参数 · 状态
RT --> CLIENT : 控制流回送：状态 · 异常 · 取消 · 超时
RT --> SHM : 数据流：MB ~ 百 MB · 本机
SHM --> CLIENT
RT --> REMOTE : 数据流：远程
REMOTE --> CLIENT
RT ..> FILE : <<forbidden>> 🔴 热路径禁止
@enduml
```

> **阅读说明**　本图是上方表格的导航摘要：控制流与数据流走**两条不同通道**，量级相差数个数量级。**`FrameDescriptor` 的必备字段、远程传输手段与两条 🔴 禁令以上方正文为准**，本图不重复其内容。虚线代表被明令禁止的路径，不是可选方案。

---

## 9. 两个工作流模型必须分开

```plantuml
@startuml
' UML 2.0 activity diagram
title 9. 两个工作流模型必须分开
skinparam shadowing false
start
partition "Job Orchestration · 任务编排" {
  :等待触发;
  repeat
    :执行一次检测;
    :每周期调用一次 Inspection Pipeline;
    partition "Inspection Pipeline · 强类型 DAG" {
      :接收 Image2D;
      fork
        :定位;
        :测量;
      fork again
        :缺陷检测;
      end fork
      :判定;
    }
    if (结果异常？) then (是)
      :恢复 / 报警;
      stop
    endif
  repeat while (NG 且需重试？) is (是) not (否)
  :进入下一周期;
}
stop
@enduml
```

| | Job Orchestration | Inspection Pipeline |
|---|---|---|
| 处理什么 | 等待、触发、循环、重试、超时、配方切换、异常恢复 | 一次采集数据的处理 |
| 拓扑 | 允许状态机与循环 | **有向无环图，禁止环路** |
| 谁表达循环 | Control 节点 / 子流程 / 状态机**显式表达** | 不允许 |

不要把工业控制过程塞进算法 DAG，也不要允许无约束的图环路。这是同类产品最常见的架构错误。

---

## 10. 运行状态模型

```plantuml
@startuml
' UML 2.0 state machine
title 10. 运行状态模型
hide empty description
skinparam shadowing false
[*] --> Created
Created --> Ready
Ready --> Running
Running --> Completed
Running --> Failed
Running --> Cancelling
Cancelling --> Cancelled
Failed --> Ready: Reset
Completed --> Ready: 下一周期
@enduml
```

节点级状态：`Idle · Waiting · Running · Succeeded · Failed · Skipped · Cancelled · TimedOut`

**节点状态是正式契约，不是调试期的临时产物**——Studio 调试、现场排错、自动恢复、RunRecord 追溯全都依赖它。

跨 C#/C++ 边界的错误必须结构化：`code · category · severity · message · details · source · requestId · recoverable · suggestedAction · nativeDiagnosticRef`。不要只传一段字符串，也不要把 C++ 异常文本直接展示给最终用户。

---

## 11. 数据契约

平台定义**自己的**数据类型。算法库与厂商 SDK 类型只能存在于适配器内部。

```text
基础     Bool / Int64 / Double / String / Array / Table / Dictionary
2D      Image2D / PixelGeometry / MetricGeometry / Region2D / Contour2D
3D      DepthMap / PointCloud / Mesh / Pose3D / Transform
结果     MeasurementResult / DetectionResult / TextResult / CodeResult
        PassFailResult / ErrorResult
```

所有数据对象具有统一逻辑头，至少表达`data_id`、类型、流内序号、时钟域与事件时间、坐标frame、producer和多输入lineage。这里不复制具体字段和布局；权威定义见[Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md)。C ABI结构、Buffer对齐和共享内存编码属于下游规格，不在总体架构中冻结。

### 已冻结的四组核心数据语义

| 契约项 | 需明确的内容 | 状态 |
|---|---|---|
| 长度与精度 | mm；像素/公制类型分离；载荷与几何精度分层 | **Data Contract v1.0 已批准** |
| 坐标与变换 | X/Y/Z、手性、frame 拓扑、变换方向与旋转表示 | **Data Contract v1.0 已批准** |
| 无效值表达 | NaN / Confidence；DepthMap/PointCloud 规则 | **Data Contract v1.0 已批准** |
| 时间与来源 | 时钟域、质量、事件语义、设备原始时间、多输入 lineage | **Data Contract v1.0 已批准** |

这四组核心语义连同来源追踪、数据访问不变量与等价判定，已在[Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md)展开为DC-1～DC-14，并由[DR-DC-S-001](./decisions/DR-DC-S-001.md)与[DR-DC-T-001](./decisions/DR-DC-T-001.md)全部批准。Data Contract单项入口已满足，但SDK/Protocol Payload、Plugin ABI、Recording Format、正式3D Viewer与算法适配等消费者生产实现仍等待DM、三份Gate A契约范围和其余入口条件。跨平台验证区分结构严格等价与按预绑定、版本化ComparisonProfile判定的数值等价，不设平台全局隐式浮点容差。

### 11.1 数据模型与管理

Data Contract回答“数据表示什么”；[《数据模型与数据管理架构》](./QiVision_数据模型与数据管理架构_v0.1.md)回答“数据由谁拥有、如何流转、何时落盘、怎样查询和删除”。核心模型是：

```text
发布前Producer私有可写
  → Seal/Publish
发布后DataObject不可变
  → DataRef沿有界Workflow Edge传递
  ├── Preview：非阻塞复制到独立Preview Pool，latest-wins
  └── Recording：按Required/Best-effort策略进入独立Staging Pool

持久化大载荷 → ArtifactRef
RunRecord/Catalog → 摘要、lineage、保留状态与引用
```

禁止建设跨热路径、预览、录制、查询和保留策略的全局 `DataManager`。逻辑身份 `data_id`、临时 `buffer_handle` 与持久化 `artifact_id/content_hash` 必须分离；generation只检测已经安全释放的陈旧引用，不能撤销仍在读取的合法内存。跨进程Lease超时只能触发隔离/终止流程，确认持有进程死亡或映射关闭后才可复用；默认Viewer与隔离插件使用独立Preview/Plugin Staging或会话导出区，不跨进程钉住Production Pool。

PLC/机器人等Actuation Result走内存内有界Deadline路径，不等待RunRecord、Recording或Artifact磁盘I/O；持久化和Durable Notification并行进行。`artifact_id`由排除创建时间、存储位置和物理分块布局的规范身份描述派生。Retention只冻结“引用不可达才可物理删除”的不变量，具体引用计数/标记清扫/增量混合算法登记为OD-1，在生产自动删除实现前单独批准。

外部副作用使用`ExternalEffectRecord`独立记录目标、幂等键、载荷摘要、Deadline、确认语义与`not_attempted/dispatching/acknowledged/applied_confirmed/failed/unknown`状态；平台不把传输成功冒充物理动作成功，也不对不支持幂等/回查的设备承诺恰好一次。若Actuation可能已生效而Required Recording随后失败，必须产生`RequiredEvidenceGapAfterActuation`正式事件，由Project/Job Policy执行预先批准的停线、批次隔离或人工处置，而不是只把Run标成普通失败。

多相机或图像+点云节点由 Workflow/Synchronization 层构造 `ExecutionInputSet`，记录本次实际输入、选择策略、参考时间、同步质量和缺失/迟到决定。不同 `stream_id` 的 `sequence_id` 不可直接比较；输出lineage和RunRecord引用实际被选中的输入。

---

## 12. 三层接口不要混为一谈

现有 QiVision 算法库已带 C ABI（`qivision_c`）。**它不是平台接口**：

```text
① 算法 C ABI（已有 · qivision_c）    算子级：创建算子、处理一张图、取结果
        ↑ 仅由 Algorithm Adapter 调用
② Platform Protocol（待建）          会话级：打开项目、校验流程、启动运行、
        ↑ Studio / Operator / SDK 调这层    取消、订阅事件、取预览、取结果、部署
③ 语言绑定（C++ / C# / Python）      对 ② 的语言习惯封装
```

其中③就是对客户交付的 **Platform SDK**。目标客户是设备厂、SI和企业视觉团队，因此Platform SDK必须与生产Runtime同阶段形成正式产品：

- 阶段A先建设供Studio使用的内部 `Platform.Client`，它也是SDK的参考实现；
- 生产集成阶段正式交付并承诺 **C++ 与 .NET Platform SDK**；
- C语言兼容层与Python绑定按明确集成需求提供，不因现有算法C ABI而自动承诺同阶段交付；
- Platform SDK只能调用②，绝不能绕过Runtime直接调用①。

> **Algorithm SDK 与 Platform SDK 是两个产品。** 前者调用算法算子，后者控制项目、Runtime、设备、结果与诊断；现有 `qivision_c` 只能证明算法库具备C ABI，不能替代Platform SDK设计。

Platform Protocol 服务面：`Session · Project · Runtime · Debug · Device · Preview · Result · Diagnostic · Capability`。每个请求携带 `request_id`、`session_id`、协议版本与超时语义；有副作用的命令必须考虑幂等性。

**🔴 Studio 绕过 ② 直接 P/Invoke 调 ① 是架构违规**——那样 Studio 就重新承担了流程执行、算法对象生命周期与数据调度。

跨层三条纪律：**粗粒度调用**（一次调用处理整张图/整片点云）、**句柄传递**（大数据留在原生侧）、**显式释放**（谁分配谁释放）。守住这三条，跨语言边界开销相对算法耗时可忽略。

C ABI 规则：不透明句柄、POD 结构含 `struct_size`、UTF-8 指针加显式长度、C++ 异常不得越界、回调声明线程与生命周期规则、Host API 与 Plugin API 分别版本化、禁止 STL/Qt/WPF/COM 私有类型跨界。

---

## 13. 项目、配方与部署包

```text
Workspace/
└── Project/
    ├── project.json
    ├── devices.json
    ├── workflows/      流程结构与参数绑定关系
    ├── recipes/        可切换的参数值
    ├── calibration/
    ├── models/
    ├── resources/      内容哈希
    └── deployment.json
```

**Workflow 定义"怎么执行"，Recipe 定义"用什么参数"。** 同一个检测流程挂多个型号配方，而不是复制多份流程。

```text
project.qvpkg
├── manifest.json
├── normalized project definitions
├── required plugin IDs and versions
├── resource hashes
├── models and calibration resources
├── target platform requirements
└── signature
```

生产部署物不是 Studio 工程目录的简单复制，而是经校验生成的 Deployment Package。部署前必须检查目标 Runtime 的操作系统、CPU 架构、插件、设备驱动、授权 Feature 与加速器能力。项目记录**插件稳定 ID 与版本**，不记录本机绝对 DLL 路径。

---

## 14. 版本兼容规则

Studio 与 Runtime 分离部署后，**版本错配是正常状态**，不能依靠「现场全部同时升级」。

| 对象 | 兼容规则 | 不兼容时行为 |
|---|---|---|
| Platform Protocol | 同 Major 允许连接；协商共同 Minor 与 Feature；未知字段必须可忽略 | Major 不同拒绝连接并返回升级建议 |
| Studio ↔ Runtime | 正式测试当前 Minor 及前两个 Minor；新功能先查 Capability | 不支持的命令在发送前禁用，**不做静默降级** |
| Project Schema | 可读取同 Major 旧 Schema 并迁移**副本**；保存后不保证旧 Studio 可再打开 | 新 Major 或未知必需字段拒绝打开，**原文件不覆盖** |
| Deployment Package | Runtime 加载同 Major 当前及前两个 Minor | 部署前与加载时双重校验 |
| Plugin Host API | 同 Major 向后兼容；Host Minor ≥ 插件声明最小 Minor | 插件隔离并输出精确缺失能力 |
| Data Contract | 同 Major 只允许向后兼容扩展；单位、坐标、时间、来源追踪与数据访问不变量的破坏性修改必须升 Major；物理 ABI/Buffer 布局按所属规格版本化 | 拒绝加载，**禁止猜测转换** |

**🔴 禁止静默猜测兼容性。** Capability Service 必须返回协议版本、项目 Schema 版本、Plugin Host API 版本、插件清单、设备能力与加速器能力。

---

## 15. 五项长期契约 vs 可替换实现

这是本架构最重要的一张表——它定义"什么不能轻易变"，而不是"哪个模块更重要"。

> v0.2 曾列四项；分离进程后 **Platform Protocol 成为第五项长期契约**，因为它现在是 Studio、Operator、SDK 三类客户端的共同依赖。

| 五项长期契约 | 可自由替换的实现 |
|---|---|
| **[Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md)**（类型、单位、坐标系、时间、来源与等价语义；已批准） | WPF 与全部 UI 框架、Viewer 宿主和渲染后端 |
| **[Platform Protocol](./QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md)**（服务面、错误模型、能力协商；Gate A最小范围已批准） | 节点画布组件 |
| **[工作流执行语义](./QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md)**（INode、端口、状态、取消、超时；Gate A最小范围已批准） | 2D / 3D Viewer 渲染实现 |
| **插件契约**（五类插件 SPI + Manifest） | 算法库实现（含现有 QiVision 算法 DLL） |
| **[项目与配方契约](./QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md)**（Project / Recipe / Deployment Schema；Gate A最小范围已批准） | 相机厂商与型号、具体工业通信协议 |

只要不破坏这五项，UI 技术、渲染库、算法、硬件、通信协议都可以换。

### 15.1 五项契约与消费者导航图

```plantuml
@startuml
' UML 2.0 component diagram
title 15.1 五项契约与消费者导航图
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
package "五项长期契约" as CONTRACTS {
  component "Data Contract v1.0\n（DC-1～DC-14 · 已批准）" as DATA
  component "Platform Protocol\n（Gate A最小范围 · 已批准）" as PROTO
  component "工作流执行语义\n（Gate A最小范围 · 已批准）" as WF
  component "插件契约\n（尚无正式草案 · 待批准）" as PLUG
  component "项目与配方契约\n（Gate A最小范围 · 已批准）" as PROJ
}
component "Studio" as STUDIO
component "Operator" as OPERATOR
component "Platform SDK 客户应用" as SDK
component "Runtime" as RUNTIME
component "五类插件" as PLUGINS

PROTO --> STUDIO
PROTO --> OPERATOR
PROTO --> SDK
DATA --> RUNTIME
DATA --> PLUGINS
DATA --> STUDIO
DATA --> SDK
WF --> RUNTIME
WF --> STUDIO
PLUG --> PLUGINS
PLUG --> RUNTIME
PROJ --> STUDIO
PROJ --> RUNTIME
@enduml
```

> **阅读说明**　本图是上方表格的导航摘要，画的是**选定的主要消费者，不是完整消费者清单**；它同时说明 Platform Protocol 为何在进程分离后升为第五项——它是 Studio、Operator、SDK 三类客户端的共同依赖。表现层侧的数据契约消费来自 §8 的 `FrameDescriptor`（其中包含数据类型、坐标系与单位），Studio 侧的工作流语义消费来自 §4 中「修改工作流结构」的产品职责划分。**完整的契约与可替换实现对照以上方表格为准，跨层依赖约束以 §16 为准。**
>
> **批准状态以 §19 决策登记表为准。** Data Contract v1.0已批准；Platform Protocol、工作流执行语义、项目与配方契约只批准Gate A最小范围，不等于完整v1.0；插件契约尚无正式批准快照。**箭头表示消费关系，不得把有限范围批准外推为完整契约或Plugin ABI已冻结。**

---

## 16. 强制依赖规则

- Studio 只能依赖 Platform Client 与协议 DTO，**不引用 WPF 的 `Platform.Client` 必须能被 CLI 与自动化测试复用**
- Studio 不直接加载厂商相机 DLL、算法 DLL、原生插件
- Runtime 只能依赖 Contracts、Host Services、Plugin SPI
- Runtime 不能依赖具体厂商 SDK 与具体算法库
- 五类插件之间**禁止直接依赖**
- 算法节点不能直接控制相机；设备插件不能执行 OK/NG 判定
- PLC / MES 协议不能进入算法或设备抽象
- 第三方库类型不得泄漏到平台公开契约
- 真机与 Replay 必须实现相同的数据源接口
- 所有错误、取消、超时、资源释放必须显式可测试
- 第三方控件不得拥有 QiVision 的项目格式或运行语义

依赖规则由 **CMake target 边界 + .NET 项目引用约束 + 头文件可见性检查 + CI 依赖审计**共同强制，不靠自觉。

---

## 17. 代码仓库结构

```text
QiVisionPlatform/
├── studio-dotnet/      Shell · Application · Documents · WorkflowEditor
│                       PropertyEditor · Viewer2D · Viewer3DHost · Platform.Client
├── runtime-cpp/        host · application · workflow · buffers · preview-service · plugin-host · adapters
├── viewer-native/      Viewer3D.Core · Viewer3D.Transport · backend adapters
├── data-services-cpp/  artifact-store · run-store · recording · catalog · retention
├── contracts/          protocol · project-schema · plugin-schema · data-contracts
├── plugins/            devices · capabilities · integrations
├── sdk/                c · cpp · dotnet · python
├── operator/           gateway · web
├── tools/              qivision-devicectl · qivision-diagnostics
├── tests/
└── packaging/
```

第一阶段保持**单仓库、两套构建入口**（`dotnet build` 与 CMake preset）。构建产物独立，不要过早拆成需要独立发布与版本同步的多仓库。

正式模块的职责、允许/禁止依赖、`MODULE.md` 要求和 Agent 写集见[模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md)。总体架构定义产品和长期契约，不重复维护每个工程模块的执行细节。

---

## 18. 分阶段建设与参考应用验收

阶段不是一套临时“MVP架构”，而是**长期架构的递增实现**。每一阶段必须交付一条能向外部人员独立演示的端到端参考应用，并保存项目包、测试数据、运行记录、性能报告和演示步骤作为证据。

多 Agent 的角色、写集、独立审查与证据格式由[AI 协作开发与审查规范](./QiVision_AI协作开发与审查规范_v0.1.md)约束；阶段 A 的入口、任务 DAG 和退出证据见[Gate A 实施准备与任务依赖](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md)。后者是执行准备，不改变本节 Gate 的产品级定义。

参考应用的完成定义属于架构门；具体负责人、计划日期和资源投入属于执行计划，必须在阶段启动前登记，但不写死在长期架构主干中。

### 阶段 A：可执行架构骨架

实现内容：

- 最小 Project/Workflow Schema；
- `Replay Source → Mock Process → Result Sink` 三节点链路；
- C++ Runtime读取并执行工作流，WPF Studio启动Debug Runtime子进程；
- Platform Protocol完成会话、启动、停止、状态、错误和日志；
- 低频预览返回与RunRecord；
- 最小不可变Artifact提交、独立Recording Staging、incomplete Run恢复和隔离Preview Service；
- Studio和Runtime使用同一工作流定义的自动测试；
- 使用开工前已批准的《Data Contract Specification》v1.0，并产出首批跨模块一致性测试证据；
- 使用已批准的数据管理DM快照，实现不可变发布、Production/Preview资源隔离与最小Artifact/Run恢复证据；
- 3D宿主冒烟验证，不建设完整3D Viewer；
- 产出《Platform Overhead Baseline》平台开销基线表。

**Gate A完成定义**：在全新环境中打开标准Replay数据，运行三节点流程，获得可追溯RunRecord；关闭/重启Debug Runtime后结果可复现；测试报告能够独立区分平台开销与业务算法耗时。

平台开销基线至少测量：

| 测量项 | 测试方式 | 必须记录 |
|---|---|---|
| 空节点调度开销 | 单节点与10/100节点DAG | P50 / P95 / P99、吞吐 |
| Platform Protocol本机往返 | 无业务负载命令 | P50 / P95 / P99 |
| 预览端到端延迟 | Runtime时间戳到Studio呈现 | P50 / P95 / P99、分辨率、帧率 |
| 数据路径复制次数 | Replay到Mock到Preview | CPU复制次数、字节量、共享内存带宽 |
| Preview生产隔离 | off/正常/慢/停/断开重复对照 | 生产吞吐/P95/P99、Production Pool等待/租约、Preview丢弃；等价区间预先登记 |
| RunRecord开销 | 开关记录对照 | 延迟、吞吐、磁盘写入 |
| 最小持久化恢复 | Run/Artifact故障注入 | incomplete恢复、临时块清理、无虚假ArtifactRef |
| 稳态资源 | 连续30分钟运行 | 内存、句柄、线程、CPU |

阶段A只产生基线；正式预算由D11结合代表性硬件和数据集冻结。以后每个版本在相同基线集上回归，不能只记录一次。

**3D冒烟指标**（代表性目标工控机）：

| 指标 | 基线 |
|---|---|
| 300万点连续旋转 | P95 ≥ 30 FPS；500万点记录实测与降级策略 |
| 输入到画面响应 | P95 < 100 ms |
| 框选操作 | 300 ms内给出结果或渐进反馈 |
| Dock拖拽 / 浮动窗口 / 工具提示 | 不存在不可接受的airspace遮挡 |
| 连续30分钟 | 无持续显存 / 内存增长 |

上述旋转指标只验证点云驻留 GPU 后的静态交互，不能代表动态更新能力。原型还必须在 300 万点 XYZ、XYZ+RGB、XYZ+Normal+Confidence 等组合下测量 1/5/10/30 Hz 全量或分块更新，记录 Preview 生成、CPU 复制、IPC 等待、GPU 上传、显示/丢弃快照和背压；30 Hz 是压力记录，不自动成为首版承诺。远程路径单独测试 LOD、带宽与首屏时间。

同时比较 `HwndHost` 原生子窗口与 `D3DImage` 可合成路径，必要时验证独立 Viewer 进程，形成 D8-B 决策证据。D8-A 责任边界已由[DR-D8-A-001](./decisions/DR-D8-A-001.md)批准，完整测试矩阵见[《3D Viewer 架构与验证方案》](./QiVision_3D_Viewer架构与验证方案_v0.1.md)。

### 阶段 B：通用2D工程闭环

参考应用：

```text
Replay / 模拟相机
  → 定位
  → 测量或OCR/Barcode
  → Logic判定
  → Result Sink
  → 2D Viewer + RunRecord
```

实现项目树、工具箱、节点画布、属性面板、强类型连接校验、Undo/Redo、保存/加载/迁移、单节点与整流程运行、2D Viewer、ROI/Overlay，并接入一组代表性的现有QiVision 2D算法。

插件契约在本阶段做第一次“黑盒验证”：示例插件只能依赖候选公开头文件、Manifest和文档构建，测试工程不得引用Runtime私有头文件；实现者不得通过修改Runtime Core迁就插件。

**Gate B完成定义**：一个未参与Runtime实现的工程师能够从空项目创建上述2D流程、调试、保存、重新打开并稳定复现结果；示例算法插件无需修改Runtime Core即可被发现、配置和执行。

### 阶段 C：生产集成与SDK交付

参考应用：

```text
真实2D相机
  → QiVision算法流程
  → OK/NG与测量结果
  → PLC触发/输出
  → Production Runtime（Windows与Linux x64）
  → 最小Operator Console
  → 客户示例程序通过Platform SDK监控运行
```

实现内容：

- 第一种真实相机插件与首个工业通信适配器；
- `qivision-devicectl` 在Windows/Linux完成枚举、连接、抓帧和诊断；
- Production Runtime服务化、生产状态机、超时、断线和恢复；
- 配方、RunRecord、诊断包、部署包、安装包和基础授权；
- **正式交付C++与.NET Platform SDK**，包括文档、示例、版本兼容与自动测试；
- 最小Operator Gateway与Console：启停、当前配方、最新结果/图像、报警、计数和设备状态；
- 候选Plugin SDK进行独立实现者测试，未冻结1.0前不承诺公共生态兼容。

Operator的HTTP/WebSocket、认证和会话管理位于独立Gateway/应用服务边界，不进入Workflow Engine；界面最小化不等于省略Runtime权限、审计和会话语义。

**Gate C完成定义**：同一部署包在Windows和Linux x64 Production Runtime完成真实相机触发、算法、PLC输出和故障恢复；另一个进程仅凭公开Platform SDK完成状态订阅、启停和结果获取；操作员不打开Studio即可完成基本生产操作。

### 阶段 D：3D、DNN与伙伴生态

3D参考应用：

```text
DepthMap / PointCloud Replay或真实传感器
  → ROI / 预处理
  → 平面、高度或点云测量
  → Logic判定
  → 3D Viewer + RunRecord
```

在D8结论与Data Contract基础上实现正式3D Viewer和点云节点；随后扩展DNN推理与模型管理、Linux ARM64/Jetson、更多设备与工业通信插件、隔离Plugin Host和认证合作伙伴Plugin SDK。Python Platform SDK根据集成需求进入本阶段；完整HMI Designer、云协作和公共插件市场仍需单独立项。

**Gate D完成定义**：3D参考项目可以在已支持目标平台部署并复现结果；点云单位、坐标系、无效值和时间语义均由正式Data Contract解释；隔离插件崩溃不会终止Production Runtime。

### 不进入首版产品切片

Linux Studio · 完整HMI Designer · 云端协作 · 公共插件市场 · 任意不可信进程内插件 · 脚本IDE · 多节点集群调度 · 所有相机品牌一次性接入 · 2D/3D/DNN同时产品化。

---

## 19. 决策登记表

### 已冻结

| 编号 | 决策 | 结论 |
|---|---|---|
| D1 | Studio 技术栈 | **WPF / .NET / C#** |
| D2 | 部署平台范围 | **Studio = Windows；Runtime + SDK + devicectl = Windows/Linux** |
| D3 | Studio 与 Runtime 进程关系 | **始终独立进程**；Debug Runtime 为子进程，Production Runtime 为服务 |
| D5 | 项目文件格式 | **JSON Schema + 二进制资源**，资源内容哈希 |

**D1 决策依据（存档）**：候选为 Qt 6 Widgets/C++ 与 WPF/.NET/C#。D2 明确 Studio 仅 Windows 后，Qt 的首要优势（Linux 桌面路径）失效；团队 C++ 与 C# 人力兼备，无组织性偏向。加权评估中 Qt 仍以 4.05:3.55 领先，差距**几乎全部来自 2D/3D 原生显示一项**——WPF 承载百万级点云需 `HwndHost`/`D3DImage` 桥接，在重 Dock 界面下存在 airspace 与事件穿透代价。

选择 WPF 是**明确的取舍**：用阶段 D 与长期的结构简单，换阶段 B 的 UI 交付速度（XAML 数据绑定做属性面板/配方/报表更快，商业图编辑控件更成熟）。该取舍成立的前提是**阶段 A 的 3D 冒烟验证通过**——若未通过且原生 Viewer/独立渲染进程方案仍不可接受，按 §16 触发条件重新评估。

> 注：另一项常被误算的因素是「现有 C++ 算法与设备集成」。在本架构下 **Studio 不直接接触算法 DLL 与厂商相机 SDK**，二者都在 Runtime 内，因此该因素对 Studio 选型近似中立，不应作为倾向 Qt 的理由。

### 待决策

| 编号 | 决策 | 影响 | 优先级 |
|---|---|---|---|
| **D7** | **Data Contract v1.0**：DC-1～DC-14已由[DR-DC-S-001](./decisions/DR-DC-S-001.md)与[DR-DC-T-001](./decisions/DR-DC-T-001.md)批准 | 数据契约入口已满足；消费者生产实现仍等待DM、其他契约和Gate条件 | **已关闭·v1.0已发布** |
| **D8-A** | **3D Viewer 责任边界**：WPF Host + 原生 C++/GPU Core + 独立 Transport；Viewer 不进入 Runtime Core；不包含GPU API、宿主、渲染库、性能预算、隔离等级及具体Transport机制 | 防止托管逐点渲染和 Runtime/UI 耦合 | **已批准：[DR-D8-A-001](./decisions/DR-D8-A-001.md)** |
| **D8-B** | 3D Viewer 宿主：`HwndHost` / `D3DImage`合成 / 独立Viewer进程；前两者需可比较证据或明确人类Waiver | 性能、airspace、隔离与工程量 | **高·由阶段 A 冒烟结论决定** |
| **D9** | 节点画布组件：yFiles / Syncfusion / 自研 | 阶段 B 工期与采购预算 | 高·阶段 B 前 |
| D4 | 认证合作伙伴 **Plugin SDK** 的开放范围与1.0冻结时点 | ABI负债与生态；阶段C先做独立实现者验证 | 中·正式对外开放前 |
| D6 | 首个参考工业通信适配器及协议 | 阶段C参考应用、平台能力覆盖与测试设备 | 中·阶段C前 |
| D10 | .NET 版本与发布形态（self-contained / framework-dependent） | 安装包体积、LTSC/IoT 兼容、离线部署与安全补丁 | 中·阶段 B 前 |
| **D11** | **平台性能预算**：调度、协议往返、预览、复制、RunRecord、资源上限 | 防止框架开销被真实算法耗时掩盖 | **高·阶段A测基线，阶段B前冻结** |
| **D12** | **数据模型与管理 DM-1～DM-16**：DM-L、DM-E、DM-S已分别由三份Decision Record批准 | Gate A数据管理语义已冻结；GC算法OD-1另行设计，生产Artifact自动物理删除仍禁止；其他Gate入口不因此自动关闭 | **最高·DM入口已关闭，OD-1开放** |

---

## 20. 架构验收原则

1. Windows Studio 创建的部署包可由 Linux Runtime 加载
2. 关闭 Studio 时 Debug Runtime 按会话策略终止；**Production Runtime 不受影响并继续运行**
3. Runtime 不安装 .NET 也能工作
4. Studio 不加载厂商相机 DLL 也能编辑与远程调试
5. 同一项目在调试与生产模式使用**同一个 C++ 执行引擎**
6. 缺少插件或平台能力时，在部署前给出可理解的诊断
7. 图像与点云不会被频繁转换为 JSON 或磁盘临时文件
8. WPF、图编辑控件、渲染库均可替换，不改变项目与 Runtime 契约
9. Linux 目标机不安装 Studio 也可通过 `qivision-devicectl` 完成基础设备诊断
10. 300 万～500 万真实点云的 WPF 宿主冒烟在阶段 A 完成；静态驻留与动态更新、本机与远程路径分别形成测试记录
11. 同 Major 不同 Minor 的 Studio / Runtime / 部署包 / 插件组合按兼容矩阵自动测试
12. 隔离插件崩溃不导致 Production Runtime 进程退出
13. 第三方算法节点无需修改 Runtime Core 即可注册
14. 阶段A产出可重复执行的平台开销基线，后续版本在相同硬件与数据集上回归
15. 阶段B示例插件只凭候选公开头文件和文档实现，不引用Runtime私有头文件
16. 阶段C客户示例程序只通过正式C++/.NET Platform SDK完成启停、订阅和结果获取
17. 任一客户或参考应用的工艺逻辑均不得进入Runtime Core、Platform Protocol与长期数据契约
18. Preview慢消费、停止或断开不增加Production Pool等待；RunRecord仍完整
19. RunRecord和Catalog不嵌入图像/点云大BLOB；Artifact缺失或未保留状态明确可见
20. Runtime/存储故障后不完整Run与Artifact不会被查询为成功完成
21. 隔离消费者崩溃后仅在进程死亡/映射关闭后回收Lease；挂起但存活时不凭心跳超时复用内存
22. 默认Actuation结果路径不等待RunRecord/Recording/Artifact磁盘I/O
23. Windows/Linux结构等价严格验证；数值结果仅按已登记ComparisonProfile比较
24. 外部命令确认丢失时不盲目重发；Actuation可能已生效而Required Recording失败时产生可审计Evidence Gap事件并执行项目策略

---

## 变更记录

| 版本 | 主要变更 |
|---|---|
| **v0.4 Gate A契约批准同步** | DM-1～DM-16以及Workflow、Project/Recipe、Platform Protocol的Gate A最小范围已获Human批准；仅关闭契约入口，不外推完整v1.0、Plugin ABI或实现型决策 |
| **v0.4 Gate A契约候选状态同步** | Workflow、Project/Recipe与Platform Protocol已形成带机器Schema、Registry/状态表、样本和Conformance向量的Gate A候选；三者仍待独立审查与Human范围批准，不等于完整契约v1.0 |
| **v0.4** | **合并 v0.2 与 v0.3 为唯一主干**。新增 §3 六层逻辑结构与进程/产品映射（层与进程正交）；§7 澄清 Control 节点边界（改变流程走向 = 平台内置；等待外部设备 = 插件提供）；§15 长期契约由四项修正为**五项**（Platform Protocol 因进程分离而升格）；§19 改为决策登记表，D1/D2/D3/D5 转入已冻结，新增 D7 数据契约四项、D8 3D Viewer 路线、D9 节点画布组件、D10 .NET 发布形态；插件体系细节改为引用子文档而非重复 |
| **v0.4 修订** | 明确横向平台的第一/第二目标客户与五项“不做”；Platform SDK升格为核心产品能力；阶段A～D改为可判定参考应用Gate；阶段A增加平台开销基线并新增D11性能预算；阶段B增加黑盒插件验证；阶段C前移C++/.NET Platform SDK与最小Operator Console；3D参考应用明确归阶段D |
| **v0.4 AI 开工准备修订** | 增加 Data Contract、模块边界、AI 协作审查和 Gate A 准备文档入口；澄清 Data Contract 逻辑语义与物理 ABI/Buffer 布局分别版本化；D7 更新为长度/精度、坐标/变换、无效值、时间/来源四组核心语义 |
| **v0.4 3D Viewer 边界修订** | 新增 3D Viewer 专题入口；D8 拆为 D8-A 责任边界与 D8-B 宿主形态；仓库增加原生 Viewer 与 Runtime Preview Service 模块；Gate A 区分静态驻留、动态更新、本机共享内存和远程 LOD 性能证据 |
| **v0.4 Gate A 入口一致性修订** | 统一 D7 时序：Data Contract v1.0 是 Gate A 消费者生产实现的入口条件；阶段 A 负责消费并形成一致性测试证据，批准前只允许文档、Bootstrap 与隔离 Spike |
| **v0.4 数据模型与管理修订** | 新增数据管理专题和D12；定义不可变DataObject、三种引用、无全局DataManager、Production/Preview/Recording资源隔离、Artifact/RunRecord边界、最小崩溃恢复与Gate A验证 |
| **v0.4 数据管理审查修订** | D7扩为DC-1~DC-14并增加ComparisonProfile；D12扩为DM-1~DM-16；补跨进程Lease安全回收、Actuation磁盘隔离、ExternalEffect/Evidence Gap、Artifact身份规范化与GC开放设计OD-1 |
| **v0.4 DM-L批准状态同步** | 登记DR-DM-L-001：冻结发布/放弃生命周期、身份/热路径、Lease/Pool/Preview安全与DataPublicationPort边界；DM-E/DM-S和完整Gate继续开放 |
| **v0.4 契约预候选索引修订** | 为Workflow、Project/Recipe、Platform Protocol三份最小预候选建立主干链接；明确其仍是A-102～A-104输入而非已冻结契约 |
| **v0.4 Bootstrap目录一致性修订** | 将总体架构的`operator-web/`与模块规则的`operator/gateway/`统一为`operator/{gateway,web}`产品域，不改变Operator Web HMI优先与Gateway安全边界 |
| v0.3 | 确定 Windows WPF Studio + 跨平台 C++ Runtime；后续修订补 3D 前置冒烟、devicectl、Debug/Production Runtime、版本兼容规则、插件隔离原则 |
| v0.2 | 主线时序、六层职责、插件与节点正交、控制流/数据流分离、两个工作流模型、运行状态模型 |
| v0.1 | 初始总体架构草案 |
