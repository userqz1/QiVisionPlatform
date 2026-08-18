# QiVision 3D Viewer 架构与验证方案

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | **D8-A 已由 DR-D8-A-001 批准；D8-B 性能与宿主路线待 Gate A 实测** |
| 日期 | 2026-08-11 |
| 适用范围 | QiVision Studio 的 DepthMap、PointCloud、Mesh 与 3D Overlay 交互显示 |
| 上游文档 | [总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md) · [Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md) · [数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md) |
| 关联文档 | [WPF 与 C++ Runtime 技术方案](./QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md) · [Gate A 实施准备](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md) |
| 外部资料状态 | 官方公开资料，截至 2026-08-11；厂商未公开的内部 UI 技术不得推断 |

---

## 1. 待批准结论

建议把 D8 拆成两层：

| 子决策 | 推荐结论 | 状态 |
|---|---|---|
| **D8-A：Viewer 责任边界** | **WPF Host + 原生 `Viewer3D.Core` + 独立 `Viewer3D.Transport` 责任边界** | **[DR-D8-A-001](./decisions/DR-D8-A-001.md) 已批准** |
| **D8-B：WPF 宿主形态** | `HwndHost` / `D3DImage` / 独立 Viewer 进程三选一或分级组合 | 必须由 Gate A 实测决定 |

D8-A 不依赖某张显卡或某个渲染库，可以现在评审。D8-B 涉及 airspace、GPU 互操作、窗口生命周期与实际性能，禁止仅凭文档拍板。

### 1.1 D8-A 批准范围

[DR-D8-A-001](./decisions/DR-D8-A-001.md)只批准以下责任边界：

1. WPF 只承担 Studio UI 与 Viewer Host；
2. 重型 3D 由宿主中立的原生 C++/GPU `Viewer3D.Core` 承担；
3. `Viewer3D.Core` 不属于 Runtime Core；
4. WPF Host 与 `Viewer3D.Core` 的控制接口只传小命令和小事件；点云、深度图等大数据不得进入 WPF 托管对象图；
5. 本机与远程预览能力分级；
6. `Viewer3D.Transport` 是独立、宿主中立且可替换的预览数据面边界，不属于 WPF Host、`Viewer3D.Core` 或 Runtime Core，也不替代 Data Contract。

**明确不在 D8-A 批准范围内**：D3D11/D3D12/Vulkan/OpenGL 后端、`HwndHost`/`D3DImage`/独立进程宿主、第三方渲染库、性能预算、进程隔离等级，以及共享内存/Socket/网络协议/序列化/压缩/GPU共享资源/零拷贝等具体 Transport 机制与物理部署形态。§5.2 的 D3D11 只是 Gate A 原型建议，不是 D8-A 的长期决定。

一句话原则：

> **WPF 负责工程软件界面；Viewer3D.Core 负责点云 GPU 资源、渲染与交互；Runtime 负责权威数据与算法，不承担本地 Studio 的交互渲染。**

---

## 2. 为什么不能只写“WPF Viewer”

“显示层”包含两类工作：

| 类型 | 典型内容 | 推荐技术 |
|---|---|---|
| 工程 UI | Dock、项目树、属性、工具栏、状态、命令、文档生命周期 | WPF / MVVM |
| 高吞吐可视化 | 数百万顶点、GPU Buffer、着色、裁剪、LOD、Picking | 原生 C++ + GPU API |

如果两者都叫“WPF Viewer”，实现者容易把 PointCloud 转成数百万个 C# 对象、`Geometry3D` 或 WPF Visual。这会造成 GC、绑定、UI 线程和可视树开销，与平台的 Buffer/零文件中转原则冲突。

因此正式命名为：

```text
QiVision.Studio.Viewer3DHost       WPF 宿主适配层
QiVision.Viewer3D.Core             原生渲染与交互核心
QiVision.Viewer3D.Transport        预览数据面与背压
```

文档中的“WPF 3D Viewer”仅表示 Viewer 出现在 WPF Studio 内，不表示点云由 WPF 图元绘制。

---

## 3. 产品边界与非目标

### 3.1 Viewer3D 负责

- DepthMap、PointCloud、Mesh 的交互显示；
- 相机、轨迹球、正交/透视投影；
- 点大小、颜色映射、法向量/强度/置信度显示；
- 坐标轴、包围盒、测量标记、选择高亮和 3D Overlay；
- 视锥裁剪、LOD、必要的点预算；
- GPU/CPU Picking、框选和渐进结果；
- 渲染统计、设备丢失、降级和诊断。

### 3.2 Viewer3D 不负责

- 改变 Data Contract 的单位、坐标和无效值；
- 执行正式 3D 测量算法或 OK/NG 判定；
- 成为 Runtime 工作流节点的隐藏实现；
- 让 Studio 持有算法库或设备 SDK 私有对象；
- 为远程连接默认传输全分辨率、全帧率点云；
- 将预览掉帧解释为生产检测丢帧；
- 把 WPF 控件类型写入 Project、Protocol 或 Plugin Contract。

---

## 4. 逻辑架构

```plantuml
@startuml
' UML 2.0 deployment diagram
title 4. 逻辑架构
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
node "QiVision Runtime · C++ · Headless" as Runtime {
  component "权威 DepthMap / PointCloud" as DATA
  component "Preview Service\n字段选择 · LOD · 降采样 · 压缩" as PREVIEW
  DATA --> PREVIEW
}

node "Viewer3D.Transport" as DataPlane {
  component "本机共享内存 / Buffer Descriptor" as LOCAL
  component "远程分块 / 压缩 / LOD Stream" as REMOTE
}

node "QiVision Studio" as Studio {
  component "Viewer3DHost · WPF" as HOST
  component "Viewer3D.Core · Native C++" as CORE
  component "Persistent GPU Buffers" as GPU
  HOST <--> CORE : 小命令与小事件
  CORE --> GPU
}

PREVIEW --> LOCAL
LOCAL --> CORE
PREVIEW --> REMOTE
REMOTE --> CORE
@enduml
```

约束：

- WPF 不接收逐点对象集合；
- Platform Protocol 的控制流与 Viewer Data Plane 分开；
- Runtime 发布预览快照后不等待 Viewer 完成绘制；
- Runtime 侧 Preview Service 可以丢弃或降级预览，但不得修改权威工作流数据，也不得反压 Workflow Engine；
- Viewer3D.Core 只依赖 Data Contract 客户端语义和 Viewer Transport，不依赖 Runtime 私有头、QiVision 算法 ABI 或设备 SDK。

---

## 5. Viewer 模块与 Runtime 接入职责

### 5.1 `Viewer3DHost`（WPF）

负责：

- Dock 文档、焦点、尺寸、DPI、主题和生命周期；
- 把鼠标、键盘、触控转换为粗粒度 Viewer Command；
- 暴露连接状态、帧统计、选择摘要和错误；
- 与 Studio Command、Undo/Redo、属性面板协调；
- 在 Viewer 不可用时呈现诊断和恢复入口。

不得：

- 为每个点创建 ViewModel/DependencyObject；
- 在 UI 线程解码或变换完整点云；
- 持有跨帧无期限有效的共享内存指针；
- 让 WPF Overlay 成为 3D 世界坐标的权威模型。

### 5.2 `Viewer3D.Core`（Native）

负责：

- 渲染线程和 GPU 设备/交换链；
- 数据上传、持久化 GPU Buffer、资源回收和设备丢失恢复；
- 相机矩阵、裁剪、LOD、着色、Picking 和 3D Overlay；
- 将世界坐标选择结果转换为小型事件返回 Host；
- 公开与 WPF、Qt 或其他宿主无关的窄 C ABI/IPC 语义。

渲染后端是可替换实现。Gate A 比较宿主形态时必须固定同一套渲染功能与核心后端，避免同时更换宿主和 GPU API。Windows 首个原型建议以 D3D11 为默认 Core 后端：`HwndHost` 可直接承载原生交换链，`D3DImage` 候选则需要 D3D9Ex 共享表面或等效互操作适配；D3D12、Vulkan 等后端在有明确收益时另行验证。具体 API 不进入五项长期平台契约。

### 5.3 `Viewer3D.Transport`

负责：

- 本机共享内存描述符或未来 GPU 共享资源描述符；
- 远程 LOD/分块/压缩预览；
- 快照 ID、字段、布局、有效期、确认和取消；
- latest-wins 背压、帧丢弃和统计；
- Runtime 与 Viewer 版本/能力协商。

Transport 不替代 Data Contract。Data Contract 定义 PointCloud 的含义；Transport 定义一次预览如何物理到达 Viewer。

### 5.4 `Runtime Preview Service`

负责：

- 通过公开 Buffer 租约异步读取已经产生的权威数据；
- 根据客户端 Capability、字段、点预算、ROI 和带宽生成可丢弃预览；
- 调用注入的公开 PreviewSink 发布预览；`Viewer3D.Transport` 服务端是一个适配器，不是 Preview Service 的硬依赖；
- 记录生成、排队、丢弃和压缩统计。

约束：

- 它是 `Runtime Host` 组合的可选应用服务，不属于 Workflow Engine 的执行语义；
- 不得修改算法输出，不得向生产链路施加背压；
- 不依赖 WPF、Viewer3D.Core 或 GPU 窗口；
- Viewer 未连接、过慢或崩溃时，检测流程继续运行。

“不反压”不是口号，必须采用[数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md)定义的隔离方式：`try_acquire` 短期生产租约、`try_reserve` 独立 Preview Pool、复制/LOD 后立即释放生产租约、后续压缩/IPC只使用 Preview Pool、队列有界且 latest-wins。不得用 generation 强制撤销仍在读取的合法内存。

---

## 6. 数据路径

### 6.1 本机 Studio + Debug Runtime

推荐路径：

```text
Runtime Buffer
  → Preview Service（可直接引用或生成 LOD）
  → Shared Memory Ring / Buffer Descriptor
  → Viewer3D.Core 只读映射
  → GPU Staging / Persistent Vertex Buffer
  → Present
```

目标是：

- 大数据不进入托管堆；
- Runtime 到共享内存的 CPU 复制次数可测；
- Viewer 映射后只进行必要的 GPU 上传；
- 静态点云只上传一次，旋转/缩放不重复上传；
- 更新点云按快照替换、分块更新或双/三缓冲处理。

“零拷贝”不能作为未经测量的口号。首版允许一次有界 CPU 复制和一次 GPU 上传，但必须记录每帧实际复制次数、字节量和等待时间。

### 6.2 远程 Studio + Production Runtime

跨机器不能使用普通共享内存。远程默认使用：

- 字段裁剪：只传 XYZ、必要颜色和选择所需 ID；
- LOD/体素降采样；
- 分块和渐进加载；
- 有损或无损压缩按用途协商；
- 限帧、latest-wins 和带宽预算；
- ROI 请求局部高分辨率。

远程模式不承诺 300 万～500 万点以 30 Hz 全量传输。若客户需要远程全量交互，必须作为单独产品指标和网络规格立项。

### 6.3 Runtime 端渲染画面

Runtime/可视化服务渲染后传输视频帧只作为远程低带宽候选：

- 优点：客户端轻、带宽可控；
- 缺点：Picking、精确测量、Overlay 编辑和交互延迟受限；
- 约束：不得把 GPU/窗口依赖引入 Runtime Core，可使用可选 Visualization Service。

它不应成为本机 Studio 的默认交互路径。

---

## 7. Viewer Render Snapshot

Data Contract 的 PointCloud 是逻辑对象。Viewer Transport 需要一个内部、版本化、可丢弃的 `RenderSnapshotDescriptor`，至少表达：

```text
snapshot_id
source_data_id / lineage reference
coordinate_frame / calibration_revision
point_count / primitive_count
available_attributes
attribute_views[]
  ├── semantic: position | color | normal | confidence | point_id
  ├── scalar_type / component_count
  ├── layout / stride / offset
  └── storage_domain / buffer_ref / valid_range
bounding_box
lod_level / total_lod_levels
update_mode: replace | append | ranges
valid_until / release-or-ack semantics
```

规则：

- Descriptor 是 Viewer 内部协议，不进入 Project Schema；
- 可接受 SoA、AoS 或 GPU 特定视图，但必须自描述；
- 未知可选 attribute 可忽略，未知必需 attribute 必须拒绝；
- source `data_id` 保持追溯，但预览 LOD 不冒充权威算法数据；
- 选择结果优先返回稳定 `point_id` 或世界坐标，不返回无生命周期保证的内存地址。

---

## 8. WPF 与 Native 的交互面

WPF → Core 只发送小命令：

```text
AttachSurface / DetachSurface
Resize / SetDpi
SetCamera / FitView / SetProjection
SetRenderStyle / SetPointBudget
BeginSelection / UpdateSelection / EndSelection
SetOverlayDescriptors
SubmitSnapshotDescriptor
ReleaseSnapshot
```

Core → WPF 只发送小事件：

```text
Ready / SurfaceLost / DeviceLost / Recovered
FramePresented / StatisticsUpdated
SelectionProgress / SelectionCompleted
CameraChanged
SnapshotAccepted / SnapshotDropped
DiagnosticRaised
```

回调必须声明线程；WPF 更新绑定状态前切回 Dispatcher。渲染线程不得同步等待 WPF UI 线程执行普通属性绑定。

---

## 9. GPU 资源与背压

### 9.1 静态数据

- 点云上传一次并驻留 GPU；
- 旋转、缩放、颜色映射尽量仅更新常量和着色参数；
- 不因 WPF `CompositionTarget.Rendering` 重建顶点数组；
- 相同 `snapshot_id` 不重复上传。

### 9.2 动态数据

- 使用双缓冲或三缓冲，上传与显示解耦；
- Viewer 落后时默认 `latest-wins`，丢弃过期预览；
- 生产 Runtime 不被 Viewer 背压阻塞；
- Preview Pool 与 Production Pool 预算隔离，压缩、IPC 和 GPU 上传不得持有生产 Buffer 租约；
- 必须分别统计 Runtime 生成、Transport 等待、GPU 上传、Present；
- 对局部变化允许 range update；对全量变化允许替换或自动降低 LOD/频率。

### 9.3 资源上限

- 设置可配置但有产品默认值的 CPU/GPU 预览预算；
- 超预算先降 LOD、字段或预览频率，不影响权威数据；
- 显存分配失败返回结构化诊断，不让 Studio 无提示退出；
- 设备丢失后可以重建 Viewer，Runtime 继续运行。

---

## 10. Picking、框选与 Overlay

重型点云的命中测试不得扫描托管点集合。

推荐次序：

1. 单点/像素 Picking：GPU ID/Depth Buffer 或原生加速结构；
2. 框选：GPU compute、分块 CPU SIMD 或渐进选择；
3. 返回：稳定 point ID、世界坐标、深度和必要属性摘要；
4. 大选择集：返回 Selection Handle/统计，不向 WPF 推送数百万索引。

坐标轴、Gizmo、点云高亮、3D 测量线和依附场景的文字优先由 Viewer3D.Core 绘制。WPF 负责属性面板和不覆盖渲染区的普通 UI。

---

## 11. Airspace 与宿主候选

| 候选 | 优点 | 主要风险 | 适用条件 |
|---|---|---|---|
| `HwndHost` 原生子窗口 | 路径直接、原生库兼容好、性能可预测 | WPF Popup/Adorner/拖拽预览的 airspace、焦点/DPI | Overlay 大多由原生 Viewer 绘制 |
| `D3DImage`/可合成表面 | 可参与 WPF 合成，WPF 浮层友好 | `D3DImage` 原生接收 D3D9 表面；现代后端需要共享表面/互操作，且存在复制、Flush、多显卡和设备丢失成本 | 必须在渲染区叠 WPF 内容且实测达标 |
| 独立 Viewer 进程 | 崩溃/依赖隔离、可独立重启 | IPC、跨进程窗口、输入、GPU 共享更复杂 | 驱动/第三方渲染库稳定性风险高 |

### 11.1 推荐原型顺序

1. 先验证 `HwndHost + Viewer3D.Core`，将场景 Overlay 放在原生渲染器中；
2. 再用相同 Core 验证 `D3DImage` 或等效合成路径；
3. 只有隔离收益明确时再验证独立进程；
4. 三条路径使用同一测试数据、相同渲染功能和相同报告格式。

### 11.2 不接受的处理

- 为规避 airspace 而把所有 Dock/Popup 功能取消；
- 用截图或低点数 Demo 代替真实点云；
- 不测拖拽、浮动窗口、DPI、多屏和设备丢失；
- `HwndHost` 不通过后直接推导 WPF 整体不适合，而不比较合成或隔离路径。

---

## 12. 性能场景必须分开

### 12.1 为什么静态旋转不够

300 万点仅 XYZ float32 约 36 MB；500 万点约 60 MB。加入 RGB、法向量和置信度后，一个快照可能达到数十到上百 MB。静态旋转只更新相机矩阵，可以在 GPU 驻留后很流畅，却不能证明持续点云替换、共享内存复制和 GPU 上传达标。

因此必须拆分：

| Profile | 目的 |
|---|---|
| P0 静态驻留 | 上传一次后旋转、缩放、框选，验证渲染和交互 |
| P1 低频替换 | 1 Hz 全量更新，验证资源回收和稳定性 |
| P2 中频替换 | 5/10 Hz 全量更新，验证上传、背压和 Preview Service |
| P3 压力记录 | 30 Hz 尝试更新，记录瓶颈、丢帧和降级；不预设为首版承诺 |
| P4 远程 LOD | 受控带宽/延迟下渐进显示和 ROI 高精度请求 |

### 12.2 数据组合

每个 Profile 至少覆盖：

- 300 万点 XYZ；
- 300 万点 XYZ + RGB；
- 300 万点 XYZ + Normal + Confidence；
- 500 万点代表性字段组合；
- organized 与 unorganized；
- 含 NaN/无效点、稀疏点和异常包围盒的数据。

### 12.3 必须测量

| 类别 | 指标 |
|---|---|
| 渲染 | FPS、Frame Time P50/P95/P99、GPU 利用率 |
| 交互 | 输入到 Present、单点 Picking、框选首反馈与完成时间 |
| 数据面 | Preview 生成、CPU 复制次数/字节、IPC 等待、GPU 上传时间/字节 |
| 背压 | 接收、显示、丢弃、覆盖快照数和原因 |
| 生产隔离 | Preview off/normal/slow/stopped/disconnected 时的生产吞吐、P95/P99、Production Pool等待和租约时长 |
| 资源 | 托管堆、原生内存、共享内存、显存、句柄、线程 |
| 稳定性 | 30 分钟增长、窗口反复开关、Dock 浮动、多屏/DPI、设备丢失 |
| 远程 | 带宽、压缩比、首屏时间、LOD 收敛时间、交互延迟 |

现有暂定基线继续保留：P0 300 万点连续旋转 P95 不低于 30 FPS、输入响应 P95 低于 100 ms、框选 300 ms 内完成或给出渐进反馈。P1～P4 的正式预算由 Gate A 基线和 D11 决定，不在没有目标硬件证据时编造。

---

## 13. Gate A D8 决策表

原型结束时必须填写。每个单元格除结果外还要标记 `tested`、`waived` 或 `not-applicable`，禁止用空白表示“默认通过”：

| 判定项 | HwndHost | D3DImage/合成 | 独立进程 |
|---|---:|---:|---:|
| P0 300万点静态 FPS/延迟 | | | |
| P2 300万点 10 Hz 更新 | | | |
| 500万点实测与降级 | | | |
| Picking/框选 | | | |
| CPU复制与GPU上传 | | | |
| Dock/Popup/拖拽 airspace | | | |
| 多屏/DPI/焦点/输入法 | | | |
| 30分钟资源稳定 | | | |
| 设备丢失与恢复 | | | |
| 实现复杂度与依赖许可 | | | |

### 13.1 技术可行性 Gate

- 至少一条宿主路径满足 P0 暂定基线；
- 动态更新有可解释的瓶颈和明确降级，不冻结 UI；
- WPF UI 线程不承担点云解码、逐点对象创建和 GPU 上传；
- Viewer慢消费、Transport/Surface失败不影响Production Runtime检测；Debug Runtime仍遵守D3会话生命周期；
- 本机与远程能力边界写入 Capability；
- D8 结论可替换 Viewer 实现而不修改五项长期平台契约。

满足本节只证明“至少存在可行宿主”，**不等于 D8-B 已完成选型**。

### 13.2 D8-B 选型 Gate

D8-B 结案必须满足下列之一：

1. `HwndHost` 与 `D3DImage`/等效合成路径均形成可比较的性能、交互、airspace、稳定性和工程成本证据；或者
2. 某条路径因明确成本不做完整验证，并形成书面 Waiver：列出未测内容、选择原因、接受的产品约束、撤销条件和责任人，由人类 Gate 批准。

独立 Viewer 进程只在进程隔离收益或第三方驱动稳定性风险明确时要求验证。`HwndHost` 先通过不能成为跳过合成路径且不记录代价的理由。

最终选择报告必须分别写出：

- 可行路径；
- 推荐路径与未选择原因；
- 接受的 airspace/Overlay/多屏/性能约束；
- 降级方案；
- 未来触发重新评估的条件。

### 13.3 重新评估条件

- 三条路径均无法满足核心交互指标；
- airspace 只能通过破坏 Studio 关键交互规避；
- 所选渲染库许可证或平台支持不可接受；
- Viewer 与 Runtime 被迫共享私有 C++ 对象或同一故障域；
- 数据面必须每帧经过多个全量托管复制才能工作。

若触发，优先重新评估 Viewer 的独立原生窗口/进程和产品交互要求；只有这些仍不可接受时，才重新评估整个 Studio UI 技术栈。

### 13.4 故障注入矩阵

| 故障 | 必须验证的结果 |
|---|---|
| Preview消费者停止读取 | Production Pool不被钉住；检测吞吐和RunRecord保持在预登记等价区间 |
| Viewer Transport断开/重连 | Production Runtime继续；丢弃、诊断和重连状态可观测 |
| Surface/GPU Device Lost | Viewer报告并恢复或降级；Runtime不依赖显示设备 |
| 独立Viewer进程被杀（若有该候选） | Production Runtime继续；Studio可重建Viewer会话 |
| Studio进程退出/崩溃 | Production Runtime继续；Debug Runtime按D3调试会话生命周期处理 |

“Viewer失败不影响Runtime”主要约束 Production Runtime 和预览数据面。若 Native Core 位于 Studio 进程内，它的进程级崩溃可能终止 Studio；是否需要把该故障域隔离为独立进程，正是 D8-B 的选择因素。不能要求 Debug Runtime 在 Studio 整体死亡后违反既定会话策略继续运行。

---

## 14. 官方公开证据

### 14.1 Microsoft WPF

微软官方明确：.NET 可以跨平台，但 WPF 只运行于 Windows；这与 QiVision 的“Windows Studio、跨平台 Runtime/SDK”边界一致。微软对 WPF/Win32 互操作的说明也明确了每个 HWND 拥有独立 airspace，WPF 像素不能任意覆盖 Win32 区域，因此 `HwndHost` 的 Popup、Adorner 和拖拽预览必须实测。

`D3DImage` 官方接口面向 Direct3D9 表面。微软同时说明，表面复制与命令缓冲 Flush 可能带来成本，多实例和跨显卡/多屏会进一步影响性能，前缓冲不可用与软件渲染也需要恢复/降级处理。因此 `D3DImage` 是需要验证的合成候选，不是天然比原生子窗口更快的结论。

参考：

- [What is Windows Presentation Foundation](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/)
- [WPF and Win32 interoperation](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/wpf-and-win32-interoperation)
- [Technology Regions Overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/technology-regions-overview)
- [WPF and Direct3D9 Interoperation](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/wpf-and-direct3d9-interoperation)
- [Performance Considerations for Direct3D9 and WPF Interoperability](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/performance-considerations-for-direct3d9-and-wpf-interoperability)

### 14.2 MVTec HALCON

HALCON 官方 Programmer's Guide 提供 `HSmartWindowControlWPF`，用于在 WPF 中承载 HALCON 图形窗口，并支持数据绑定/MVVM。HALCON/.NET 同时是托管接口到原生 HALCON 库的桥接，而不是把视觉内核改写成 WPF。其 3D 资料描述 OpenGL 3D 显示、GPU 缓存和交互式对象模型。

这支持“WPF 宿主 + 原生视觉/渲染核心”的模式，但不能证明 HDevelop 或 MERLIC 内部采用 WPF。

参考：

- [HALCON Programmer's Guide](https://www.mvtec.com/fileadmin/Redaktion/mvtec.com/products/halcon/documentation/halcon/programmers_guide.pdf)
- [HALCON 3D Vision Solution Guide](https://www.mvtec.com/fileadmin/Redaktion/mvtec.com/products/halcon/documentation/solution_guide/solution_guide_iii_c_3d_vision.pdf)

### 14.3 Cognex VisionPro

VisionPro 9.10 官方发布说明称：传统 VisionPro 工具通常提供 WinForms 编辑控件，部分 VI 工具提供 WPF 控件，并可借助 `ElementHost` 嵌入 WinForms。这证明成熟工业软件允许混合 UI/控件技术，而不是要求整套产品使用单一渲染框架。

公开资料不能据此证明 QuickBuild 内部整体采用 WPF。

参考：

- [VisionPro 9.10 About This Release](https://support.cognex.com/docs/vpro_0x090A00/support/EN/AboutThisRelease.pdf)

### 14.4 MVTec MERLIC

MERLIC 官方矩阵显示 Creator/Designer 仅 Windows，而 RTE/Frontend 支持 Windows/Linux；其系统要求列出 Direct3D、OpenGL、Vulkan 等图形 API。该资料支持“Windows 工程界面与跨平台运行环境分离”，但没有公开 Creator 的内部 UI 框架。

参考：

- [MERLIC Supported Platforms and System Requirements](https://www.mvtec.com/doc/merlic/26.03/manual/en-us/Content/About_merlic/system_requirements.html)

### 14.5 Zebra Aurora

Zebra 官方将 Aurora Vision Studio 描述为具有 3D 能力的图形化工程环境；Aurora Imaging Library 面向 C++、C#/.NET 提供处理、标注和显示能力。公开资料说明 Studio 与视觉库/显示能力可以分层交付，但未披露 Studio 内部使用 WPF、Qt 或其他 UI 技术。

参考：

- [Aurora Vision Studio](https://www.zebra.com/us/en/products/oem/software/aurora-vision-studio.html)
- [Aurora Imaging Library 产品规格](https://www.zebra.com/content/dam/zebra_dam/en/tech-specs/imaging-library-tech-specs-en-us.pdf)

### 14.6 可借鉴结论

厂商公开证据能支持的是：

- 工程 UI 与视觉/渲染核心分层；
- .NET/WPF 可以承载厂商视觉窗口；
- WinForms/WPF/原生窗口混合在商业产品中存在；
- Windows Studio 与 Linux Runtime 可以分离。

公开证据**不能**支持的是：

- 某厂商完整 Studio 一定使用 WPF；
- 提供 .NET API 就等于内部 UI 是 .NET；
- 支持 3D 就证明百万点性能达到 QiVision 指标；
- Windows-only Studio 就必然采用 WPF。

---

## 15. 评审清单

### D8-A

- [x] 同意 WPF 只做 Studio UI 与 Viewer Host — [DR-D8-A-001](./decisions/DR-D8-A-001.md)
- [x] 同意重型 3D 由原生 Viewer3D.Core/GPU 承担 — [DR-D8-A-001](./decisions/DR-D8-A-001.md)
- [x] 同意 Viewer3D.Core 不进入 Runtime Core — [DR-D8-A-001](./decisions/DR-D8-A-001.md)
- [x] 同意 WPF Host 与 Viewer3D.Core 的控制接口只传小命令和小事件，点云/深度图大数据不进入 WPF 托管对象图 — [DR-D8-A-001](./decisions/DR-D8-A-001.md)
- [x] 同意本机与远程预览能力分级 — [DR-D8-A-001](./decisions/DR-D8-A-001.md)
- [x] 同意 Viewer3D.Transport 是独立、宿主中立、可替换的数据面边界，不属于 Host/Core/Runtime Core且不替代Data Contract — [DR-D8-A-001](./decisions/DR-D8-A-001.md)
- [x] 确认本次不批准 GPU API、宿主形态、渲染库、性能预算、隔离等级、具体Transport机制或物理部署形态 — [DR-D8-A-001](./decisions/DR-D8-A-001.md)

以上勾选只作批准索引；D8-A 的权威批准范围、不可变输入和条件以 [DR-D8-A-001](./decisions/DR-D8-A-001.md) 为准。Reviewer PASS不等于批准。

### D8-B

- [ ] HwndHost 原型证据完整
- [ ] D3DImage/合成原型证据完整
- [ ] 独立进程是否需要已有证据
- [ ] 静态与动态点云分别测试
- [ ] airspace、多屏、DPI、设备丢失完整测试
- [ ] 形成选择、降级与撤销条件
- [ ] HwndHost与合成路径均有可比较证据，或缺失路径已有明确人类Waiver

---

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 | 首版。拆分 D8-A Viewer 责任边界与 D8-B WPF 宿主形态；定义 WPF Host、Native Core、Transport、Runtime Preview Service、本机/远程数据路径、Render Snapshot、GPU 背压、Picking/Airspace、静态/动态性能矩阵；纳入 Microsoft WPF 互操作约束及商业厂商公开证据边界 |
| v0.1 审核修订 | 明确 D8-A 不包含 D3D11 等后端选型；D8-B 区分技术可行性与宿主选型 Gate，引入双路径证据/人类 Waiver；补充 Preview Pool 隔离和按 Runtime 生命周期解释的故障注入矩阵 |
| v0.1 Transport范围一致性修订 | 将独立、宿主中立、可替换的Viewer3D.Transport责任边界纳入D8-A索引；同时明确不批准任何具体传输机制、零拷贝方案或物理部署形态 |
| v0.1 D8-A批准索引修订 | 发布DR-D8-A-001，逐项批准Host/Core/Transport责任边界并保持D8-B及所有具体技术选型未批准 |
