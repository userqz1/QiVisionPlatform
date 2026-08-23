# QiVision Studio：WPF 与 C++ Runtime 技术方案

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | 当前实施建议 |
| 日期 | 2026-08-11 |
| 适用前提 | QiVision Studio 只要求 Windows；Runtime 需要 Windows/Linux |
| 3D 专题 | [3D Viewer 架构与验证方案](./QiVision_3D_Viewer架构与验证方案_v0.1.md) |
| 数据生命周期 | [数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md) |

## 1. 决策结论

```text
QiVision Studio       C# + .NET + WPF
QiVision Runtime      C++17/20 Headless Process
QiVision Algorithms   现有 C++ + C ABI
QiVision Operator     Web HMI
QiVision SDK          C / C++ / .NET / Python（按阶段交付）
```

WPF 是 Studio 的实现技术，不是平台边界。QiVision 的长期边界是项目格式、Runtime 协议、数据契约、插件契约和公开 ABI。

## 2. 为什么选择 WPF

在 Windows-only Studio 的前提下，WPF 的主要价值是缩短复杂工程软件 UI 的建设周期：

- XAML、模板和数据绑定适合属性面板、项目树和状态面板；
- MVVM 适合复杂文档状态、命令、Undo/Redo 和异步调试；
- Windows 桌面控件和商业组件生态成熟；
- C# 适合大量非实时业务逻辑和 UI 编排；
- 现有 QiVision C ABI 可以支撑必要的原生互操作；
- 算法性能由 C++ Runtime 决定，不由 WPF 决定。

选择 WPF 的代价是完整 Studio 不具备 Linux 桌面版本。该限制已被当前产品决策接受。

## 3. 解决方案边界

Studio 产品的模块组成和品牌由 [QiVision PEP](../pep/README.md) 的 Product Definition 派生；本文只定义 Platform Core 提供的 Studio/Runtime 技术边界，不定义母产品的组合流程。

```plantuml
@startuml
' UML 2.0 deployment diagram
title 3. 解决方案边界
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
node "托管进程：QiVision Studio" as Managed {
  component "WPF Views" as View
  component "ViewModels" as VM
  View --> VM
  component "Application Services" as App
  VM --> App
  component "Platform Client" as Client
  App --> Client
}
node "原生进程：QiVision Runtime" as Native {
  component "Platform Server" as Server
  component "Workflow Engine" as Engine
  Server --> Engine
  component "Algorithm Adapter" as Adapter
  Engine --> Adapter
  component "Device / Integration Plugins" as Plugins
  Engine --> Plugins
}
Client <--> Server : 控制协议
component "QiVision C ABI" as ABI
Adapter --> ABI
@enduml
```

### 3.1 Studio 可以知道

- 项目、流程、节点和端口的描述；
- 参数 Schema、默认值、范围和可见性；
- Runtime、设备和节点的状态；
- 调试事件、结果摘要和预览帧；
- 目标机器的能力清单和部署诊断。

### 3.2 Studio 不应该知道

- 厂商相机对象、句柄和回调类型；
- 算法库内部 C++ 类；
- Runtime 内部线程、缓冲池和调度器对象；
- CUDA、TensorRT、PCL 或其他实现对象；
- 插件二进制的私有类型。

## 4. WPF Studio 分层

```text
QiVision.Studio.Shell
    窗口、Dock、菜单、命令、主题、工作区布局

QiVision.Studio.Application
    用例编排、会话、部署、验证、通知

QiVision.Studio.Documents
    项目文档、脏状态、Undo/Redo、自动保存、恢复

QiVision.Studio.WorkflowEditor
    节点画布视图、端口交互、选择、连线、布局

QiVision.Studio.PropertyEditor
    根据 Parameter Schema 生成编辑器

QiVision.Studio.DeviceTools
    设备发现、配置、采集诊断界面

QiVision.Studio.Viewer2D
    图像、ROI、Overlay、坐标变换、像素检查

QiVision.Studio.Viewer3D
    点云/深度图预览；后续阶段

QiVision.Platform.Client
    Runtime 会话、命令、事件订阅、重连

QiVision.Platform.Contracts
    由协议定义生成的 DTO，不包含 UI 逻辑
```

依赖方向只能从上层指向下层。`Platform.Client` 不引用 WPF；它应能被命令行工具和自动化测试复用，并作为阶段C正式C++/.NET Platform SDK的协议语义参考实现。Studio专用状态和界面便利接口不得污染公开SDK。

## 5. MVVM 使用规则

### 5.1 ViewModel 负责

- 把应用服务状态转换成可绑定状态；
- 暴露命令、选择状态和验证消息；
- 协调弹窗、导航和工具窗口；
- 取消异步操作并处理断线重连；
- 不持有原生图像所有权。

### 5.2 Domain/Document Model 负责

- 工作流编辑模型；
- 节点、端口和连接的稳定 ID；
- 项目文档状态和版本迁移；
- 参数值及其 Schema 引用；
- 与具体画布控件无关的 Undo/Redo 操作。

### 5.3 View 负责

- 可视树、布局、动画和输入；
- 命中测试、拖拽和缩放；
- 图像/点云渲染；
- 不直接发送 Runtime 命令。

## 6. 流程画布设计

流程画布组件只负责交互和显示，QiVision 自有 `WorkflowDocument` 才是权威模型。

```text
WorkflowDocument
├── Nodes
│   ├── NodeInstanceId
│   ├── NodeTypeId + Version
│   ├── Position（编辑信息）
│   └── ParameterValues
├── Connections
│   ├── SourceNode/Port
│   └── TargetNode/Port
└── Groups / Comments / Breakpoints
```

当使用 yFiles、Syncfusion 或其他图组件时，需要实现单向适配：

```text
QiVision WorkflowDocument
       ↓ View Adapter
第三方 Graph Control Model
```

禁止直接保存第三方控件的私有序列化格式作为 `.qvp` 项目。

首个技术原型必须验证：

- 500 个节点时的缩放、拖动和选择；
- 强类型端口连接与非法连接提示；
- Undo/Redo；
- 复制、粘贴、删除和分组；
- 大项目保存与加载；
- 节点运行状态高频更新不会阻塞 UI。

## 7. 属性编辑器

Runtime 或插件通过描述协议提供参数定义：

```json
{
  "id": "threshold",
  "displayName": "Threshold",
  "type": "double",
  "default": 128.0,
  "minimum": 0.0,
  "maximum": 255.0,
  "unit": "gray",
  "editor": "slider",
  "runtimeMutable": true
}
```

Studio 根据 Schema 生成对应编辑器。需要支持：

- 基础类型、枚举、数组、表格和对象；
- 单位、范围、精度、必填和表达式；
- 条件可见性和条件启用；
- 离线编辑与在线参数；
- 参数验证错误；
- 参数版本迁移；
- 自定义编辑器扩展点。

插件不能要求 Studio 引用插件私有的 WPF 控件才能使用基本节点。自定义编辑器只能作为受控增强能力。

## 8. 进程与通信

### 8.1 Debug Runtime Host：本地调试模式

```text
QiVisionStudio.exe
    └── 启动 QiVisionRuntime.exe --mode debug --session <id>
            ├── 建立控制通道
            ├── 建立事件通道
            └── 建立预览共享内存
```

Studio 负责：

- 启动、连接、超时和优雅关闭；
- 检测 Runtime 意外退出；
- 收集退出码、日志和转储路径；
- 提供重启调试会话选项；
- 使用Windows Job Object等机制确保调试子进程在会话异常结束后可回收；
- Runtime崩溃不带着Studio退出，Studio可重建调试会话。

Debug Runtime由调试会话所有，正常情况下Studio结束会话时也结束该Runtime，不承担长期生产任务。

### 8.2 Production Runtime Host：本机或远程生产模式

Production Runtime由Windows Service Manager、systemd或运维脚本启动，生命周期独立于Studio。Studio可以连接本机或远程Production Runtime：

- 使用认证与加密通道；
- 默认只订阅必要的状态和降采样预览；
- 修改项目、配方和在线参数必须有权限与审计；
- 调试能力根据 Runtime 模式和许可证限制；
- 断线后按照会话 ID 恢复状态，不盲目重复命令。

需要在开发机验证生产行为时，应单独启动Production Runtime控制台/服务宿主并连接它，而不是延长Debug Runtime子进程的生命周期。两个Host共享同一Runtime Core和Platform Protocol，仅在宿主、权限、调试能力和生命周期上不同。

### 8.3 协议设计

协议语义的正式评审靶子见[Platform Protocol最小预候选](./QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md)。本节只保留服务面摘要，不构成第二份协议权威；建议先冻结协议语义，再决定具体传输实现。协议至少包含：

```text
Session Service      创建/恢复/关闭会话
Project Service      打开、验证、发布项目
Runtime Service      启动、停止、取消、复位
Debug Service        单步、断点、节点运行
Device Service       枚举、连接、参数、采集
Preview Service      订阅、取消订阅、帧描述
Result Service       结果和 RunRecord
Diagnostic Service   日志、指标、错误和诊断包
Capability Service   平台、插件、设备和加速器能力
```

每个请求至少携带 `request_id`、`session_id`、协议版本和超时语义；具有副作用的命令应考虑幂等性。

### 8.4 跨平台设备诊断CLI

Studio中的设备页面和 `qivision-devicectl` 使用同一Device Service语义。Windows/Linux现场机不安装Studio也能执行枚举、设备信息、连接测试、单帧抓取和网络诊断。

正常模式由CLI连接Production Runtime，避免与生产进程争抢设备；维护模式必须先停止相关Job并释放设备，再启动最小Diagnostic Device Host复用C++设备插件。CLI不引用WPF，也不复制另一套设备适配逻辑。

## 9. 图像与点云预览

### 9.1 首期预览路径

首版 2D 与低频数据摘要以调试可用为目标：

- Runtime 侧可选 Preview Service 以非阻塞短租约读取公开 Buffer，复制/LOD到独立 Preview Pool 后立即释放生产租约；压缩、IPC与Viewer等待不得反压 Workflow Engine；
- 控制预览分辨率和最大帧率；
- 2D Viewer 可使用托管可显示格式；重型 3D 不进入托管点对象路径；
- 原始数据仍保留在 Runtime；
- 用户需要像素级检查时，按 ROI 请求原始区域。

完整所有权、资源池与丢弃规则见[《数据模型与数据管理架构》](./QiVision_数据模型与数据管理架构_v0.1.md)。这样可以先完成产品闭环，不把共享纹理和 GPU 互操作变成首版阻塞项。

### 9.2 生产级本机路径

```text
Runtime Buffer Pool
       ↓ 写入
Runtime Preview Service（字段裁剪 / LOD / 限帧）
       ↓ 发布
Shared Memory Ring Buffer
       ↓ FrameDescriptor
Studio Preview Client
       ↓
Studio Viewer Host
       ↓
Native Viewer Core（重型3D）/ 2D Viewer实现
```

`FrameDescriptor` 至少包含：

- 共享内存区域 ID 与代次；
- 帧序号和时间戳；
- 数据类型、宽、高、通道、步长；
- 像素格式或点字段布局；
- 坐标系与单位；
- 有效期和释放/确认语义。

禁止默认把每帧完整图像复制为多个托管数组，也禁止通过临时 BMP、PNG、PLY 文件连接模块。

## 10. 2D Viewer 分阶段

### 首版

- 灰度、RGB 和基础像素格式；
- 缩放、平移、适应窗口和 100%；
- 十字线、像素值和坐标显示；
- Rectangle、Circle、Polygon 等 ROI；
- Region、Contour、检测框、文字等 Overlay；
- Overlay 与图像坐标保持分离；
- 限帧预览。

### 后续

- 共享内存高帧率路径；
- 多图层和混合；
- 超大图像分块；
- GPU 纹理共享；
- 标定坐标、世界坐标和多坐标系显示；
- 录制回放时间轴。

Viewer 对外依赖平台数据契约，不依赖 QiVision 算法内部对象。

## 11. 3D Viewer 策略

完整 3D Viewer 不进入首版关键路径，但 **3D 宿主与性能风险必须在阶段 A 前置验证**。冻结 Data Contract 只解决逻辑语义，不能替代渲染、数据上传和 airspace 验证。

D8 分为两层，完整方案见[《3D Viewer 架构与验证方案》](./QiVision_3D_Viewer架构与验证方案_v0.1.md)：

| 子决策 | 推荐/处理 |
|---|---|
| D8-A Viewer 责任边界 | **已批准：[DR-D8-A-001](./decisions/DR-D8-A-001.md)**。WPF 是 Studio UI 与 Host；重型 3D 由原生 C++/GPU `Viewer3D.Core` 承担；独立Transport负责数据面；不包含D3D11等后端和宿主选型 |
| D8-B 宿主形态 | Gate A比较`HwndHost`、`D3DImage`/合成路径；必须有可比较证据或人类Waiver，独立Viewer进程按隔离收益验证 |

正式模块命名：

```text
QiVision.Studio.Viewer3DHost       WPF：Dock、生命周期、输入命令、状态
QiVision.Viewer3D.Core             Native：GPU Buffer、渲染、Picking、LOD、Overlay
QiVision.Viewer3D.Transport        本机共享内存 / 远程LOD数据面 / 背压
```

WPF 与 Native 之间只传小命令、小事件和版本化 Buffer/Render Snapshot Descriptor；禁止为每个点创建 C# 对象、ViewModel、WPF Visual 或 Geometry。Viewer 故障不得影响 Runtime 检测。

性能测试必须区分：

1. 点云上传一次后的静态旋转、缩放和框选；
2. 1/5/10/30 Hz 全量或分块动态更新；
3. 本机共享内存预览与远程 LOD/压缩预览；
4. XYZ、XYZ+RGB、XYZ+Normal+Confidence 等不同字段组合。

暂定 P0 基线仍为 300 万点旋转 P95 不低于 30 FPS、输入响应 P95 低于 100 ms、框选 300 ms 内完成或给出渐进反馈；500 万点必须记录实测和降级。动态更新预算由 Gate A 基线与 D11 冻结，禁止用静态旋转成绩代替动态传输能力。

阶段 A 结束时必须形成 D8-B 书面结论。只有所有原生宿主/合成/隔离路径均无法满足核心交互和 Studio 功能时，才重新评估整个 WPF 路线。

## 12. Runtime 与插件规则

Runtime 使用三个主要插件类别：

| 插件 | 职责 | 示例 |
|---|---|---|
| Device Plugin | 采集和硬件控制 | 2D相机、3D传感器、光源、IO |
| Capability Plugin | 工作流处理能力 | 定位、测量、OCR、点云、DNN |
| Integration Plugin | 外部系统连接 | PLC、机器人、MES、数据库 |

插件清单必须声明：

- 插件 ID 和语义版本；
- Runtime Host API 版本；
- 操作系统和 CPU 架构；
- 依赖的厂商运行库；
- 注册的节点和设备类型；
- 所需授权 Feature；
- 可选的 GPU/加速器要求。

Studio 通过 Runtime 的 Capability Service 获取这些信息，而不是自己扫描并加载原生插件。

第三方插件按照信任等级运行：官方内置插件和通过认证的合作伙伴插件可以在受控条件下进程内加载；普通第三方插件默认运行在独立Plugin Host，崩溃、内存泄漏和依赖冲突不得直接破坏Production Runtime。公开插件ABI、签名、权限和认证流程见 [第三方插件体系设计](./QiVision第三方插件体系设计_v0.1.md)。

## 13. 错误模型

跨 C#/C++ 边界的错误必须结构化：

```text
Error
├── code
├── category
├── severity
├── message
├── details
├── source component
├── operation/request ID
├── recoverable
├── suggested action
└── native diagnostic reference
```

不要只传一段字符串，也不要把 C++ 异常文本直接展示给最终用户。Studio 显示用户消息，同时保留工程诊断信息。

## 14. 构建与发布

建议使用一个仓库、两套主要构建入口：

```text
dotnet build          Studio 与 .NET Client
CMake preset          Runtime、插件与原生 SDK
```

CI 至少生成：

- Windows Studio 安装包；
- Windows Runtime 包；
- Linux x64 Runtime 包；
- 协议兼容测试结果；
- 项目 Schema 迁移测试结果；
- 插件 ABI 检查结果；
- 第三方依赖和许可证清单。

发布版本需要记录 Studio、Runtime、协议、项目 Schema 和插件 Host API 的独立版本，不要让一个版本号替代全部兼容性规则。

最低兼容规则：

- Platform Protocol同Major可连接，通过Capability协商共同Minor和Feature；Major不同拒绝连接；
- Studio正式测试当前Runtime Minor及前两个Minor；
- Runtime向后加载同Major当前及前两个Minor的部署包；
- Studio可迁移旧Project Schema副本，不覆盖原文件；旧Studio不承诺打开新Schema；
- Plugin Host API同Major向后兼容，Host Minor必须不低于插件声明的最小Minor；
- 连接、部署和插件加载前都必须显式校验，禁止静默猜测兼容。

## 15. 首个原型验收

建议用15～20个工作日完成主体原型，并在同一阶段安排2～3个工作日的3D风险冒烟验证：

1. WPF Shell、Dock、项目树和属性面板；
2. 节点画布及三种模拟节点；
3. C++ Runtime 独立进程执行同一工作流；
4. Studio 启停 Runtime、取消任务、显示日志和节点状态；
5. 4096×3000 图像限帧预览与 ROI/Overlay；
6. Runtime 崩溃、断线、重启和会话恢复；
7. 项目保存、加载、损坏检测和最小版本迁移；
8. Windows Studio 发布项目，命令行 Runtime 加载执行。
9. 原生渲染区嵌入 Dock，使用 300万～500万真实点云分别测试静态驻留和 1/5/10/30 Hz 动态更新，并记录帧率、GPU上传、复制、背压、框选、输入延迟、资源增长和 airspace。

原型的核心不是界面美观，而是证明：

- WPF 不进入 Runtime；
- Studio 不实现第二套执行逻辑；
- 跨语言边界可诊断；
- 图像传输不会成为架构死角；
- 项目格式不依赖流程画布控件。
- 3D Viewer宿主路线在阶段A明确，不把最大技术风险推迟到阶段D。
- WPF 只承载 Viewer Host，重型点云不进入托管逐点渲染路径。

## 16. 需要单独采购/验证的组件

正式选型前分别验证：

- Dock 布局组件；
- 节点画布组件；
- 属性表格组件；
- 2D 渲染控件方案；
- 3D 渲染方案；
- 图表、报表和日志控件；
- 安装、自动更新和崩溃收集方案。
- Studio目标.NET版本及其支持生命周期；
- framework-dependent与self-contained发布方式的安装体积、补丁、安全更新和离线部署差异；
- 代表性的Windows 10/11、LTSC/IoT Enterprise工程机兼容性；
- x64单架构发布、原生依赖探测以及未安装.NET Desktop Runtime时的行为。

商业组件必须确认开发者许可、产品许可、再分发权、离线部署、源代码托管和长期维护条件。第三方控件不能拥有 QiVision 的项目格式或运行语义。

### 16.1 节点画布候选（决策 D9）

| 候选 | 许可 | 特点 | 主要风险 |
|---|---|---|---|
| yFiles WPF | 商业 | 图编辑、自动布局、Undo/Redo、大图性能成熟 | 采购成本、供应商绑定 |
| Syncfusion Diagram (WPF) | 商业（含小企业免费授权档） | 控件套装齐全，与属性/报表控件同源 | 与 Dock/属性控件捆绑选型 |
| DevExpress Diagram | 商业 | 控件生态完整，MVVM 支持好 | 同上 |
| 自研 Canvas | — | 完全可控，无授权成本 | 命中测试、缩放、框选、大图性能需自建，工期风险最高 |

**选型判据不是画布本身好不好看，而是三条**：① 500 节点规模下的缩放/拖动/框选流畅度；② 能否接受单向适配（QiVision `WorkflowDocument` → 控件模型），控件私有序列化格式**绝不能**成为 `.qvp` 项目格式；③ 高频节点状态刷新是否阻塞 UI 线程。

> **参考但不可直接使用**：开源 [FlowCV](https://github.com/FlowCV-org/FlowCV) 的形态（C++ 数据流 + 节点编辑器 + 插件 SDK + Headless Runtime）与 QiVision 目标接近，但采用 **GPL-3.0**，闭源商业产品不得复制或链接其代码。仅可作为架构与交互参考。Node-RED（Apache-2.0）可参考节点搜索分类、流程导入导出、调试消息与插件包管理的交互设计。

### 16.2 许可证检查清单

闭源商业交付前逐条确认：

1. 记录每个组件的准确版本、提交号和许可证文本；
2. 区分动态链接、静态链接、源码修改和分发义务；
3. 不仅检查主库，还要检查其依赖与示例资源；
4. **GPL 组件不得未经评估进入闭源交付物**；
5. LGPL 组件需确认可替换性、许可证随附和修改源码义务；
6. 商业控件费用按开发者数、产品数和部署模式向厂商确认；
7. 第三方 UI 组件不得定义 QiVision 的工程文件与 Workflow 长期标准；
8. 每个设备/算法插件提供第三方许可证清单，明确驱动是否由用户单独安装；
9. 最终结论由公司法务或合格的软件许可证顾问确认。

## 17. 最终约束

```text
WPF 可替换
.NET Client 可替换
节点画布可替换
2D/3D Viewer 可替换

Project Schema 不可轻易破坏
Platform Protocol 不可随意破坏
Data Contract 不可随意破坏
Plugin Contract 不可随意破坏
Runtime Execution Semantics 不可随意破坏
```

只要守住这些边界，WPF 能够帮助 QiVision 更快构建第一版商业 Studio，同时不牺牲 Linux Runtime 和多语言 SDK。

---

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 Protocol索引修订 | §8.3改为引用Platform Protocol最小预候选作为唯一评审靶子，本节只保留服务面摘要 |
| v0.1 3D 边界修订 | D8 拆为责任边界与宿主形态两层；明确 WPF 只做 Viewer Host，重型点云进入原生 C++/GPU Core；补充静态/动态、本机/远程分离的 Gate A 验证要求 |
| v0.1 | 首版。确定 Windows WPF Studio、跨平台 C++ Runtime、多语言客户端和可替换 UI 组件的技术路线 |
