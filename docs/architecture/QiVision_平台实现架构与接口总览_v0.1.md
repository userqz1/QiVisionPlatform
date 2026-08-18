# QiVision 平台实现架构与接口总览

| 项目 | 内容 |
|---|---|
| 状态 | 实现基线候选 v0.1 |
| 目的 | 用一份图和接口目录说明平台如何落成代码；不替代总体架构、长期契约和各模块 `MODULE.md` |
| 适用范围 | Studio、Runtime、插件宿主、Operator、SDK、2D/3D Viewer、设备/算法适配、数据持久化 |
| 明确不冻结 | C++具体函数签名、ABI布局、Transport/Codec、GPU后端、队列容量、线程数量和性能数值 |

## 1. 总体结论

**与母产品的关系**：本文映射的是 Platform Core 代码与运行时接口。Platform Core 经平台 CI 形成 Platform Release 和 Capability Catalog，再由 [QiVision PEP](../pep/README.md) 的 Forge 消费并派生 Product Distribution。PEP/Forge 不是本文六层运行平台的新一层。

QiVision不是一个把UI、算法、相机和数据库编译进同一进程的桌面程序，而是由稳定契约连接的产品组合：

- **Studio**：Windows、C#/.NET/WPF，负责工程编辑、节点画布、调试和部署；
- **Runtime**：C++、Windows/Linux，负责设备、工作流、算法、结果、记录和生产生命周期；
- **Plugin Host**：隔离普通第三方插件的独立进程；
- **Operator**：浏览器HMI，经Gateway访问Runtime，不直接连设备或算法；
- **Platform SDK客户端**：C++/.NET/Python客户应用，经同一Platform Protocol访问Runtime；
- **Viewer3D.Core**：宿主中立的原生渲染核心，WPF只负责承载，不绘制百万点点云。

```plantuml
@startuml
' UML 2.0 deployment diagram
title 1. 总体结论
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
node "Windows工程机" as ENG {
  component "Studio\nWPF Shell · Node Editor · Viewer Host" as STUDIO
  component "Platform Client" as CLIENT
  component "Viewer3D.Core" as V3D
  STUDIO --> CLIENT
  STUDIO --> V3D
}

node "Windows或Linux生产机" as PROD {
  component "Runtime Host" as HOST
  component "Protocol Server" as PROTO
  component "Operator Gateway" as GATEWAY
  component "Application Services" as APP
  component "Workflow Engine" as WF
  component "Buffer Service" as BUFFER
  component "Preview Service" as PREVIEW
  component "Device Service" as DEVICE
  component "Plugin Host Manager" as PLUGIN
  component "RunRecord · Artifact · Recording" as STORE
  HOST --> PROTO
  HOST --> GATEWAY
  HOST --> APP
  PROTO --> APP
  GATEWAY --> APP
  APP --> WF
  WF ..> APP : 运行事实
  WF --> BUFFER
  WF --> DEVICE
  WF --> PLUGIN
  APP --> STORE
  WF ..> PREVIEW : 只发布事实
}

CLIENT <--> PROTO : Platform Protocol\n控制与服务面
PREVIEW --> V3D : 共享内存或远程LOD\n公开数据面
component "Operator Web" as OP
OP <--> GATEWAY : HTTPS/WebSocket
component "客户HMI/SDK" as SDK
SDK <--> PROTO : Platform Protocol
component "相机 · PLC · 机器人" as HW
HW <--> DEVICE
component "QiVision C ABI/第三方算法" as ALG
ALG <--> PLUGIN
@enduml
```

图中箭头表示运行期调用或数据流，不表示CMake/.NET构建依赖；权威构建依赖仍以《模块边界与依赖规则》为准。Workflow只把运行事实交给应用端口和`DataPublicationPort`，不在调度线程直接执行磁盘I/O；持久化通过应用服务或独立Staging完成。

## 2. 六层实现结构

层是职责，不等于进程。Runtime内部可以先同进程实现，但模块边界不得因此消失。

| 层 | 核心模块 | 输入 | 输出 | 长期状态 | 禁止事项 |
|---|---|---|---|---|---|
| ① 表现层 | `S-SHELL`、`S-DOMAIN`、`S-EDITOR`、`S-VIEW2D`、`S-VIEW3D-HOST`、Operator Web | Project/Recipe模型、Runtime状态、预览帧 | 编辑命令、运行命令、部署请求 | 编辑会话、布局偏好 | 不加载算法DLL、厂商SDK或Runtime私有类型 |
| ② 应用服务层 | Project、Recipe、Deployment、Job、Run、Audit、Artifact/Recording应用服务 | 协议命令、Recipe快照、运行事实 | 用例结果、RunRecord、事件 | Project/Revision、部署与审计事实 | 不直接执行算法，不持有厂商对象 |
| ③ 运行时层 | `R-WORKFLOW`、`R-BUFFER`、`R-PREVIEW` | Workflow快照、DataRef/Buffer能力、取消/Deadline | Node事实、DataPublication、运行状态 | 仅Runtime生命周期内状态 | 不依赖具体相机、算法库、WPF和数据库 |
| ④ 能力插件层 | `R-PLUGIN`、Source/Process/Logic/Control/Sink节点 | Plugin Manifest、节点输入、Host Service | 节点输出、状态、诊断、ExternalEffect事实 | 插件实例与隔离会话 | 不拥有Project、Recipe或UI状态 |
| ⑤ 适配器与硬件层 | 候选`R-DEVICE`、`R-ADAPTER`、Algorithm/Device/Integration Adapter | 平台公共数据与设备命令 | 标准化数据、设备状态、动作确认 | 设备会话、配置代次 | 不把厂商类型、算法私有C++类型带入Core |
| ⑥ 基础内核与契约层 | `R-BASE`、`C-DATA`、`C-WORKFLOW`、`C-PROTOCOL`、`C-PROJECT`、`C-PLUGIN` | 无上层业务输入 | 稳定类型、错误、时钟、取消与契约 | 版本化契约 | 不反向依赖任何业务模块，不演变成万能utils |

## 3. 每层的内部结构

### 3.1 Studio表现层

```text
S-SHELL
 ├─ S-DOMAIN       Project/Recipe编辑模型、命令、验证、Undo/Redo
 ├─ S-EDITOR       节点画布、端口连线、Schema驱动属性编辑器
 ├─ S-VIEW2D       图像、ROI、Overlay、坐标映射
 ├─ S-VIEW3D-HOST  Dock宿主、输入路由、小型选择事件
 └─ S-CLIENT       与UI无关的Platform Protocol客户端
```

关键边界：

- 画布控件只负责交互和呈现，Workflow图模型、验证和Undo/Redo归`S-DOMAIN`；
- 商业Dock/Graph控件必须包在Adapter后面，不能成为Project文件格式的Owner；
- `S-CLIENT`不依赖WPF，以便CLI、测试、客户HMI和未来其他UI复用；
- 2D Viewer可以使用WPF组合，但像素级热路径应使用位图/GPU批量绘制，不创建逐像素对象；
- 3D Viewer的点数据、GPU Buffer、LOD、Picking归`Viewer3D.Core`。

### 3.2 Runtime应用服务层

应用服务层将外部命令转换成稳定用例，不把协议DTO直接传入工作流：

```text
Protocol DTO
  → Application Command
  → Project/Recipe/Deployment校验
  → Job状态机
  → Workflow Run
  → Run/Artifact/Recording事实
  → Protocol Event / Operator状态
```

| 服务端口 | 责任 |
|---|---|
| `IProjectService` | 加载、保存、Revision、兼容检查，不执行工作流 |
| `IDeploymentService` | 将不可变Revision与资源解析成Deployment快照 |
| `IJobService` | 启动/停止生产Job，选择Recipe并管理跨Run策略 |
| `IRunService` | 创建单次Run、调用Workflow、聚合终态与错误 |
| `IArtifactService` | 不可变Artifact提交与引用；不承载Run业务语义 |
| `IRunRecordService` | 追加运行事实、lineage、ExternalEffect与终态 |

这些名称描述语义Owner，不是已冻结的C++接口名。

### 3.3 Runtime执行层

`R-WORKFLOW`是调度核心，但不成为所有服务的Owner：

- 输入是已经解析并冻结的Workflow/Recipe快照；
- 节点只通过窄Host Service获取Buffer、设备会话、日志、时间、取消和发布能力；
- 边上传递受控DataRef/Buffer能力，不通过全局DataManager；
- 调度线程只发布有界事实，不内联执行Preview、压缩、IPC和磁盘I/O；
- 多输入节点记录实际选中的DataRef与选择策略，不能靠不同stream的sequence_id猜配对关系。

`R-PREVIEW`是旁路观察者：订阅`DataPublicationPort`，非阻塞尝试取得短租约，复制/裁剪/LOD到独立Preview Pool后立即释放Production Lease。Viewer断开、挂起或过慢只能丢预览，不能改变生产节拍。

### 3.4 插件与节点层

插件是**装载、版本、信任和授权单位**；节点是**Workflow中的执行角色**。一个插件可提供多个节点，节点不能反过来拥有插件生命周期。

| 插件种类 | 典型节点 | 私有依赖 |
|---|---|---|
| Device Plugin | Camera Source、Digital Input | 相机/采集卡厂商SDK |
| Algorithm Plugin | Locate、Measure、OCR、Barcode、DNN | `qivision_c`或第三方算法引擎 |
| Logic Plugin | Compare、Branch、Aggregate | 通常无厂商依赖 |
| Control Plugin | Trigger、Motion Command | PLC/运动控制SDK |
| Sink Plugin | Result Output、MES Upload | 通信库/客户接口 |

普通第三方插件默认在隔离Plugin Host进程运行。进程内插件只用于可信、认证且确有性能需要的能力。

### 3.5 硬件与适配层

硬件层不是一套厂商SDK包装集合，而是两级边界：

```text
Workflow Device Node
  → Device Host Service / DeviceSessionRef
  → Device Service（发现、仲裁、会话、配置代次、状态）
  → Device Adapter（平台语义↔厂商语义）
  → Vendor SDK / Driver / Hardware
```

`R-DEVICE`目前仍是候选模块。正式设计必须覆盖：Provider与设备身份、独占/共享会话、重连与配置代次、采集写入Buffer的所有权、触发/时间质量、工业I/O确认语义、现场诊断CLI。厂商SDK兼容性问题限制在Adapter构建和Plugin Host故障域内，不降低Runtime Core使用的C++标准。

### 3.6 数据与持久化层

| 模块 | 权威内容 | 不拥有 |
|---|---|---|
| `R-BUFFER` | 临时载荷、Lease、View、generation、Pool预算 | data_id业务含义、持久化策略 |
| `D-ARTIFACT` | 不可变载荷、checksum、Manifest原子提交 | Run终态和查询UI |
| `D-RUNSTORE` | Run事件、lineage、ExternalEffect、终态 | 图像/点云大BLOB |
| `D-RECORDING` | Recording策略、独立Staging、Required/Best-effort结果 | Workflow调度和Actuation关键路径 |
| `D-CATALOG` | 可重建索引和查询 | Artifact内容真相 |
| `D-RETENTION` | Retention/Tombstone/清理执行 | OD-1批准前的自动物理删除 |

## 4. 接口体系

QiVision必须同时存在六类接口，不能用“一个SDK”代替它们。

| 接口 | 边界 | 主要调用者 → 实现者 | 数据规模 | 兼容与版本Owner | 当前状态 |
|---|---|---|---|---|---|
| Algorithm C ABI | 算法能力 | Algorithm Adapter → `qivision_c` | 图像/结果，本机调用 | 现有QiVision算法库 | 已存在；与平台C++标准解耦 |
| Platform Protocol | 跨进程控制/服务面 | Studio/SDK/Operator Gateway → Runtime | 小消息、命令、状态、事件 | `C-PROTOCOL` | Gate A最小范围已批准；Transport/IDL未冻结 |
| Platform SDK | 客户应用语言绑定 | C++/.NET/Python应用 → Platform Protocol | 与协议一致 | SDK发布与协议兼容矩阵 | 尚未实现 |
| Plugin SPI/ABI | Runtime扩展 | 第三方/自有插件 → Plugin Host Services | 节点调用、受控Buffer能力 | `C-PLUGIN` | 正式契约仍缺，是当前明显空白 |
| Internal Module Ports | Runtime内部模块 | Application/Workflow/Buffer/Device/Store之间 | 进程内小对象和能力引用 | 各模块Owner | 语义已有，具体头文件随模块实现冻结 |
| Preview Data Plane | 大数据预览 | Runtime Preview → Viewer/客户预览端 | MB～数百MB，可丢弃 | Data/Preview能力与Transport版本 | 责任边界已定；编码/Transport未冻结 |

### 4.1 内部接口最小目录

以下是实现必须提供的语义操作，不是最终函数签名：

| Owner | 接口面 | 最小操作 | 关键不变量 |
|---|---|---|---|
| `R-BASE` | Status/Error | 构造、分类、cause、跨边界映射 | 不包含协议DTO和业务错误枚举 |
| `R-BASE` | Clock/Deadline | 单调时钟、UTC关联、到期判定 | 间隔不用墙钟；不隐藏全局超时 |
| `R-BASE` | Cancellation | 创建、观察、组合、原因 | 不杀线程，不持有业务对象 |
| `R-BUFFER` | Write | reserve、map-write、seal、publish、abandon | Publish前消费者不可见；失败可归因 |
| `R-BUFFER` | Read | acquire、map-read、unmap、release | generation防陈旧引用；合法Reader不被强撤 |
| `R-BUFFER` | Export | create-session、export、heartbeat、quarantine、close | 超时不等于死亡；映射关闭前不复用 |
| `R-WORKFLOW` | Definition | validate、load immutable snapshot | 不接收UI对象和厂商对象 |
| `R-WORKFLOW` | Run | start、cancel、observe、finalize | 每次attempt独立身份；状态单调 |
| `R-WORKFLOW` | Node Host | inputs、outputs、buffer、device、clock、cancel、publish | 节点只能获得声明Capability |
| `R-WORKFLOW` | Publication | bounded try-publish fact | 不在调度线程执行订阅者工作 |
| `R-DEVICE`候选 | Provider | enumerate、capabilities、diagnostics | Provider身份与设备身份分离 |
| `R-DEVICE`候选 | Session | open、configure、start/stop、close | session_epoch与配置代次防迟到事件 |
| `R-PREVIEW` | Subscription | subscribe、update-demand、unsubscribe | latest-wins、有界、断开不反压 |
| `D-ARTIFACT` | Commit | begin、write、verify、atomic-commit、abort | 提交前不可见；内容与身份规则稳定 |
| `D-RUNSTORE` | Run Facts | append、record-effect、finalize、recover | 只存引用；副作用与Recording正交 |
| `R-PROTOCOL` | Application Facade | command、query、subscribe | DTO只在协议边界；不直调具体算法节点 |

## 5. 三条关键运行链路

### 5.1 工程编辑与部署

```text
Studio Editor
 → S-DOMAIN命令/Undo
 → Project/Workflow Schema验证
 → 不可变Revision
 → Platform Protocol Deploy
 → Runtime Deployment Service
 → Capability/版本检查
 → 可运行Deployment快照
```

### 5.2 单次检测

```text
Trigger
 → Job选择Recipe快照
 → Workflow创建Run
 → Device Source写入Production Buffer并Publish
 → Algorithm/Logic节点消费只读View并产生结果
 → Sink在Deadline内产生Actuation Result
 → RunRecord与Recording并行收口
 → Run终态与诊断事件发布
```

### 5.3 预览

```text
Workflow发布DataPublication事实
 → Preview try-acquire短租约
 → 字段裁剪/ROI/LOD复制到Preview Pool
 → 立即释放Production Lease
 → 本机共享内存或远程编码
 → Viewer上传GPU
```

## 6. 线程、所有权与故障域

| 区域 | 执行约束 | 故障处理 |
|---|---|---|
| Workflow调度线程 | 只做状态推进和有界发布，不做磁盘/IPC/压缩 | 节点错误转换为结构化Execution Fact |
| Node执行器 | 可使用受控Worker/设备回调，但必须遵守Deadline和取消 | 节点失败不破坏Engine状态机 |
| Device I/O | 由Adapter/Provider线程桥接，不让厂商回调直接进入Core | 断线、重连、迟到回调按session_epoch隔离 |
| Preview | 独立队列和预算，允许丢帧 | Viewer慢、挂起、断开不影响生产 |
| Recording/Artifact | 独立Staging和I/O线程 | Required与Best-effort产生不同事实 |
| Plugin Host | 默认隔离进程、Capability最小授权 | 崩溃可重启/熔断；不得凭超时复用仍映射内存 |
| Studio | UI线程只处理交互、小消息与GPU呈现 | Studio退出不终止Production Runtime |

## 7. 当前设计完整度与补齐顺序

| 范围 | 当前完整度 | 下一动作 |
|---|---|---|
| 总体产品/进程/六层 | 已有权威设计 | 保持稳定，不继续扩写 |
| Data/Workflow/Project/Protocol语义 | Gate A范围已批准 | 在A-101/A-102～104产物基础上生成/实现 |
| `R-BASE` | 完整MODULE候选 | 建A-201并实现 |
| `R-BUFFER` | 完整MODULE候选 + 生命周期Spike | A-101、A-201后建A-202并实现 |
| 硬件集成 | 有专题，`R-DEVICE`仍为候选 | 在设备生产代码前补模块边界和Host Service接口 |
| `R-WORKFLOW` | 契约存在，正式MODULE尚未进入main | A-203前补模块级线程/端口/错误设计 |
| `R-PROTOCOL`、`R-PREVIEW`、`R-HOST` | 总体边界存在，缺MODULE | 分别在A-204/A-211/A-206前补齐 |
| `R-PLUGIN`与Plugin ABI | 专题存在，正式C-PLUGIN契约缺失 | 第三方插件生产实现前优先补齐 |
| 数据持久化模块 | 数据管理语义已定，模块接口未细化 | A-210/A-209/A-212前分别补齐 |
| Studio节点编辑器与UI组件管理 | 总体模块边界存在，缺正式专题/MODULE | Runtime纵向链路可运行前并行设计，不阻塞A-201/A-101 |
| 3D Viewer | D8-A已批准，D8-B待实测 | 不用文档代替宿主与性能测试 |

## 8. 收口规则

本文之后不再为“每个模块都先写一部长文”而阻塞代码。执行规则是：

1. 总体架构、六层边界和接口分类先由Architecture Owner审阅；
2. 某模块进入生产实现前，只补该模块缺失的职责、公共端口、线程/所有权、错误和测试设计；
3. 具体C++/C#签名与测试一起在Work Item中实现和审查，不在脱离代码的文档里假定；
4. 新设计若改变已批准契约或本总览边界，才升级为架构决策；普通实现细节由模块Owner决定；
5. 文档格式、证据包装和图表美化不得取代接口正确性、生命周期、错误路径和跨平台验证。
