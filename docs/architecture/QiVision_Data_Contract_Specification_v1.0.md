# QiVision Data Contract Specification

| 项目 | 内容 |
|---|---|
| 文档版本 | **v1.0** |
| 状态 | **RELEASED · DC-1～DC-14全部经人类批准** · ABI/内存布局明确下沉 |
| 日期 | 2026-08-11 |
| 规格等级 | **长期规格**，与 Platform Protocol、Plugin ABI 同级 |
| 批准记录 | [DR-DC-S-001](./decisions/DR-DC-S-001.md) · [DR-DC-T-001](./decisions/DR-DC-T-001.md) |
| 关联决策 | **关闭总体架构D7的数据语义决策**；约束D8（3D Viewer）、D11（性能预算）；不单独解除其他Gate A条件 |
| 上游文档 | [总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md) |
| 生命周期规格 | [数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md) |

> **本文档的性质**：数据契约是五项长期契约中**最先被所有代码依赖、最难事后更改**的一项。它先于 Platform Protocol 与 Plugin ABI 确定，因为后两者都要传输它定义的类型。
>
> **本文档的读法**：§1给出长度、坐标、无效值和时间四组基础语义；§2～§4补齐来源追踪、精度、数据访问不变量和等价判定；§7汇总 **DC-1～DC-14** 的正式批准索引。规范性批准输入与条件以两份Decision Record为准。
>
> **边界声明**：本文只定义跨进程、跨语言、跨插件都必须一致的**逻辑语义与不变量**。C 结构体布局、对齐、SoA/AoS、共享内存描述符、引用计数和序列化编码属于 SDK Interface、Platform Protocol 或 Plugin ABI，不在本文冻结。语义契约与物理表示可以分别演进，不得混为一个版本承诺。

---

## 1. 四组基础语义（v1.0已批准）

这四组语义决定了所有后续类型的基础。**它们一旦被代码依赖就极难更改**——不是改几个函数，而是所有算法、所有插件、所有录制包、所有客户集成同时受影响。

### 1.1 长度单位

| 方案 | 说明 |
|---|---|
| **A. 固定 mm**（推荐） | 所有具有物理长度量纲的契约字段一律使用毫米，不可配置 |
| B. 固定 m | SI 单位，PCL / HALCON 部分接口的惯例 |
| C. 可配置 | 由项目或设备决定，契约携带单位标记 |

**推荐 A：固定 mm，不可配置。**

本条只规范**物理长度量纲**。像素坐标是图像采样网格的索引量，不具有物理长度量纲，不受本条约束，其约定见 DC-3；角度单位见 DC-2。不得因为某字段名称含 `coordinate`、`position` 或 `depth` 就跳过其逻辑类型所声明的量纲。

理由：

1. **客户是设备厂与 SI，他们的下游是 PLC 和机器人**。ABB、KUKA、FANUC、安川的位姿接口全部是 mm。选 m 意味着每一次机器人交互都要转换，而单位转换错误是这个行业最常见的现场事故之一。
2. **mm 不强迫所有数值使用同一精度**。float32 在 1000 mm 量级的相邻可表示值约为亚微米级，适合大规模深度/点云载荷；标定、几何、测量和变换仍使用 float64，避免累计误差。单位选择与存储精度是两项不同决策。
3. **可配置是三个方案里最差的**。每个 API 都要回答"什么单位"，错误只在集成时暴露；录制包跨版本产生歧义；一致性测试无法编写；插件作者必然有人写错。**配置项不能替代决策。**

选错的代价：选 B（m）后果可控但持续摩擦——每个机器人/PLC 接口加转换，工程师读数不直观。**选 C（可配置）后果最严重**：单位歧义会渗入录制包与插件生态，事后收敛需要全生态升 Major。

**角度单位**：契约层一律**弧度**（避免内部反复转换）；Parameter Schema 通过 `unit` 字段标注，Studio 面向工程师**显示为度**。转换只发生在 UI 边界。

---

### 1.2 坐标系约定

需要同时定死三件事，缺一件都会出现半像素或符号错误。

#### ① 2D 图像坐标

| 方案 | 原点语义 |
|---|---|
| **A. 像素中心为整数**（推荐） | `(0,0)` 是左上角第一个像素的**中心**；图像有效范围 `[-0.5, width-0.5]` |
| B. 像素角点为整数 | `(0,0)` 是图像左上角**角点**；像素中心在 `(0.5, 0.5)` |

**推荐 A**，X 向右、Y 向下。与 OpenCV 一致，标定结果可直接使用。

> **这一条是最容易被忽略、代价又最实在的。** A 与 B 相差**半个像素**。在 20 µm/px 的测量系统上，半像素就是 10 µm 的系统性偏差——远大于多数项目的精度预算。不定死它，标定、ROI、亚像素边缘、Overlay 绘制会各按各的理解实现，最终误差无法归因。

#### ② 3D 相机坐标系

| 方案 | 轴向 |
|---|---|
| **A. 视觉惯例**（推荐） | 右手系，X 右、Y 下、Z 沿光轴指向场景 |
| B. 图形学惯例 | 右手系，X 右、Y 上、Z 指向相机后方 |

**推荐 A。** 与 OpenCV 相机模型一致，标定输出（内参、外参、畸变）可直接使用，无需翻转。

原点语义必须与轴向一起确定：

- 对中心投影的 `camera:<deviceId>`，原点是投影中心（针孔模型光心），`Z = 0` 是通过该原点且垂直于 `+Z` 的平面；
- 对远心、正交或其他不存在唯一投影中心的模型，不得虚构光心；投影模型必须显式定义版本化的参考原点或参考平面，以及它与输出 frame 的关系；
- `sensor:<deviceId>` 或设备原生坐标若采用外壳基准面、标定参考平面、发射器位置等其他原点，Device Plugin 必须转换到声明的规范 frame，或提供到该 frame 的版本化显式变换；
- 原点、参考平面和转换依据必须进入投影/标定模型并由 `calibration_revision` 标识，不得只写在 metadata 或设备说明文字中。

选 B 的代价：图像坐标到 3D 的映射需要翻转 Y，标定库输出需要转换，**符号错误高发且难排查**。

> 渲染管线（OpenGL/D3D）使用不同惯例是正常的。**转换发生在 Viewer 内部，不得外泄到数据契约**。

#### ③ 坐标系标识与关系

`CoordinateFrameId` 是稳定、不透明、区分大小写的 UTF-8 标识。建议使用命名空间字符串：

```text
world                 已标定项目约定的全局坐标系（可选，不强制存在）
camera:<deviceId>     相机坐标系
sensor:<deviceId>     3D 传感器输出坐标系（可能与 camera 不同）
robot:<robotId>       机器人基坐标系
tool:<robotId>        机器人工具坐标系（TCP）
fixture:<id>          夹具/工作台
workpiece:<id>        工件坐标系
```

| 方案 | 结构 |
|---|---|
| **A. 有根森林**（推荐） | 每个 frame 在一个标定快照内最多一个 parent；允许多个互不连通的根 |
| B. 强制单根树 | 所有 frame 必须连接到 `world` |
| C. 任意图 | frame 之间可有多条有效变换路径 |

**推荐 A：有根森林。** 已完成联合标定的 frame 位于同一棵树中，路径唯一；尚未标定的相机、机器人或夹具可以各自成为根。强制 `world` 会迫使未标定系统伪造变换，任意图则会产生多条不一致路径。`world` 是项目可选约定，不是所有数据合法性的前提。

变换方向与数学约定必须显式固定：

```text
T_target_source：把 source 中的坐标变换到 target
p_target = R_target_source × p_source + t_target_source
```

- 数学表达使用**列向量**；矩阵在线性存储中的行主序/列主序属于 ABI，不属于本规格；
- 平移单位为 mm，所有空间 frame 都是右手系；
- 同一标定快照内，每个非根 frame 最多一个 parent；
- 不连通 frame 之间请求变换必须明确失败，禁止返回单位矩阵或猜测关系；
- 第一版静态变换带 `calibration_revision`；动态变换与时间插值另立规格，不在 v1.0 暗示支持。

---

### 1.3 无效值表达

| 方案 | 说明 |
|---|---|
| **A. NaN 唯一权威**（推荐） | 深度用 NaN 标记无效；Confidence 独立表示质量，不承担有效性语义 |
| B. 独立 Mask | 单独一张 `uint8` 有效性图 |
| C. Confidence = 0 | 用置信度为零表示无效 |
| D. 多者共存 | 上述并存，实现自行选择 |

**推荐 A。**

理由：

1. **NaN 自然传播**。任何算术运算遇到 NaN 结果仍是 NaN，无效性不会因为某个算法忘记检查而丢失。Mask 方案要求**每一个算法作者都记得查**，而这必然有人漏。
2. **Mask 是第二份真相，必然不同步**。算法更新了 depth 却忘了同步 mask，产生的 bug 极其隐蔽——数据看起来有效，实际是陈旧值。
3. **Confidence = 0 混淆了两种不同语义**。"无效"意味着该点不存在、不能参与任何计算；"置信度低"意味着该点存在但质量差、可以降权参与。把二者压成一个数，就永久失去了区分能力。
4. **D（共存）等于没有决策**，会让每个消费者都要处理三种情况。

实现约束：

- 编译时**不得启用假定无 NaN 的快速数学优化**（如 `-ffast-math`、`/fp:fast` 的 NaN 假设），否则 NaN 语义会被静默破坏。这一条必须进 CI 检查。
- 比较运算须使用显式 `std::isnan`，不得依赖 `x != x` 之外的隐式行为。
- 现代 x86-64 上 NaN 本身无性能惩罚（有惩罚的是非规格化数），不构成性能理由。

**PointCloud 的无效点规则**（必须与 DepthMap 区分）：

| 点云类型 | 无效点处理 |
|---|---|
| **Unorganized**（无序） | **不包含无效点**。它是一个点列表，无效点直接不入列 |
| **Organized**（有序，`width × height`） | **用 NaN 占位**，保持索引与源 DepthMap 像素一一对应 |

Organized 点云的规范写入方必须把无效位置的 X/Y/Z **全部写为 NaN**；读取方发现位置三分量中任一分量为非有限值时，必须把整点视为无效。该索引处的颜色、法向量、置信度和其他辅助属性不具有有效语义，消费者必须忽略；写入方不得使用 `±Inf`、零坐标或仅 `confidence = 0` 作为另一种无效占位表示。

> 这条区分不写清，organized ↔ unorganized 转换会**静默丢失像素对应关系**，导致点云无法回溯到源图像位置——ROI 反查、2D/3D 融合、缺陷定位全部失效。

**Image2D 不引入无效值概念**。灰度与彩色图的每个像素都有效；需要表达"只关心某区域"时使用 `Region2D`。

---

### 1.4 时间语义

| 方案 | 权威时钟 |
|---|---|
| **A. 主机单调钟为权威 + 时钟域与并存记录**（推荐） | `event_time_ns` 用单调钟；携带时钟域，并可同时携带 UTC 与设备原始时间 |
| B. 设备时钟为权威 | 直接使用相机报告的时间戳 |
| C. 主机 UTC 墙钟为权威 | 使用系统 wall clock |

**推荐 A。** 每个数据对象携带规范化事件时间；时钟域、质量和原始设备时间必须可辨认，不能只传一个没有纪元的整数：

| 字段 | 时钟源 | 用途 | 可跨机器比较 |
|---|---|---|---|
| `event_time_ns` | Runtime **单调钟** | 同一时钟域内排序、间隔、超时、节拍统计 | 否 |
| `clock_domain_id` | Runtime 实例/启动周期 | 判断两个单调时间是否可比较 | — |
| `wall_clock_ns` | UTC 纳秒，可选 | 记录、报表、人读和尽力跨机器对齐 | 仅在同步误差已知时 |
| `device_time` | 设备原始值 + tick 频率 + 设备时钟域，可选 | 诊断、硬触发/PTP分析、重新映射 | 否 |
| `time_quality` | 质量枚举 + `uncertainty_ns` | 说明事件时间如何得到及误差上界 | — |
| `event_time_semantics` | 事件语义枚举 | 说明`event_time_ns`代表曝光、采集、接收还是派生参考时刻 | — |
| `clock_mapping_ref` | 不可变时钟映射引用，可选 | 解释跨时钟域推导使用的映射版本、有效区间与误差 | 按映射声明 |
| `acquisition_interval_ns` | 从事件参考时刻起的采集持续时间，可选 | 表达非瞬时采集的整体时间区间 | — |
| `temporal_model_ref` | 版本化采集时间模型引用，可选 | 表达滚动快门、线扫等非同时采集的行/线时间关系 | — |

理由：

- **设备时钟不可作权威**：不同厂商纪元不同、存在漂移、断线重连后跳变，且多设备之间无共同基准。
- **UTC 墙钟不可作权威**：会被 NTP 校正**向后跳变**，导致"后采集的帧时间戳更早"，破坏排序与间隔计算。
- **单调钟是同一 Runtime 内排序的权威**，但不能脱离 `clock_domain_id` 跨进程启动周期比较。RunRecord 必须保存单调时间、时钟域，以及可用时的 UTC 映射。

当`event_time_ns`由设备/PTP/其他时钟域映射到Runtime单调钟时，`clock_mapping_ref`是必需字段；直接由同一Runtime单调钟观察到的`host-event`/`host-receive`不需要伪造映射引用。该引用至少解析到以下不可变事实：

```text
ClockMapping
├── mapping_id / revision
├── source_clock_domain / target_clock_domain
├── source_valid_interval
├── mapping_model / parameters
├── uncertainty_ns
└── exact_source_artifact_hash
```

同一个`mapping_id/revision`不得原地改写。映射更新后产生新revision；每个DataObject引用实际使用的revision。映射引用只证明转换依据，不把不同Runtime的单调时间自动变成可比较；跨机器比较仍必须检查共同时间基准、有效区间与不确定度。

`time_quality` 至少包含：

```text
hardware-synchronized   已映射到主机时钟域的硬件/PTP时间
device-derived          由设备时间和已知映射推导
host-event              主机观察到明确事件的时间
host-receive            仅知道数据到达主机的时间
derived                 派生数据继承或选择输入参考时间
```

`event_time_semantics`至少包含：

```text
exposure-start        全局同时曝光的开始
exposure-midpoint     全局同时曝光的中点
exposure-end          全局同时曝光的结束
acquisition-start     滚动快门、线扫或其他区间采集的开始参考
acquisition-end       区间采集的结束参考
host-receive          主机收到数据的时刻
event-occurrence      非成像事件自然发生时刻
derived-reference     派生/融合数据选择的参考时刻
```

`time_quality`回答“这个时间如何得到、误差多大”，`event_time_semantics`回答“这个时间代表什么”；二者都必须携带且不得互相推断。例如`device-derived`既可能是`exposure-start`也可能是`acquisition-start`，不能只凭质量枚举猜事件含义。

**全局快门的面阵图像和对应DepthMap的目标事件语义是`exposure-start`。** 如果设备不能提供或可靠推导，插件必须使用实际可证明的语义与质量，例如`host-receive`，不得把接收时间伪装成曝光开始。曝光时长在设备可提供时使用一等可选字段`exposure_time_ns`；需要曝光中点的算法据此计算，字段缺失表示能力不足，不填假值。

滚动快门、线扫和其他非同时采集数据不得冒充全帧单一曝光。它们的`event_time_ns`默认以`acquisition-start`为参考；已知时必须携带`acquisition_interval_ns`。若生产者或消费者声称可以做逐行/逐线时间定位，还必须携带`temporal_model_ref`，解析到版本化的行/线时间函数、方向、周期/曝光参数及配置revision。若只能证明采集结束或主机接收，则使用实际语义；区间或模型缺失时，消费者不得声称相应粒度的精确同步。

非成像事件使用其自然发生时刻；派生数据的参考时间规则见 §2 的来源追踪。一个通用`event_time_ns`不能脱离`event_time_semantics`、`time_quality`和数据类型被解释为“永远是曝光开始”。

**多设备同步**：第一版**不承诺硬件级同步**，只承诺同一 Runtime 进程内单调钟可比。Device Plugin 通过 Manifest 声明同步能力：

```text
syncCapability: none | software | hardware-trigger | ptp
```

`stream_id`标识**一次生产者输出端口的流实例**。Runtime重启、Plugin Host重启、设备重连、输出端口重新实例化，以及任何可能让序号复位或连续性无法证明的边界，都必须生成新的`stream_id`；不得复用旧流ID后从较小序号重新开始。Replay也必须生成新流，通过正式`ReplayOrigin`追溯原流。

`sequence_id`在明确的`stream_id`内严格递增，用于重复、乱序和间隔诊断；不要求连续，允许因采集、调度、预览或记录策略出现间隔。间隔只能证明该流观察到序号缺口，不能单独证明数据在哪一层丢失。不同流之间不得比较或按相等序号配对；计数空间耗尽前必须开启新`stream_id`，禁止回绕。设备源流通常一设备一采集流，派生节点的每个输出端口拥有自己的流，不继承输入序号。

---

## 2. DataHeader

所有平台数据对象携带统一的**逻辑头**。下列表示不是 C ABI 结构体布局：

```text
DataHeader
├── data_id                  全局唯一、不可复用的数据对象 ID
├── type                     平台逻辑类型 ID
├── stream_id                产生该对象的逻辑流
├── sequence_id              在 stream_id 内严格递增
├── event_time_ns            规范化到 clock_domain_id 的单调时间
├── clock_domain_id          Runtime 实例/启动周期的时钟域
├── wall_clock_ns?           可选 UTC 时间
├── time_quality             时间来源与质量
├── event_time_semantics     该时间代表的事件含义
├── uncertainty_ns?          可选误差上界
├── device_time?             原始值、tick 频率、设备时钟域和回绕信息
├── clock_mapping_ref?       跨时钟域推导实际使用的不可变映射
├── acquisition_interval_ns? 非瞬时采集的整体持续时间
├── temporal_model_ref?      非同时采集的版本化行/线时间模型
├── coordinate_frame         数据所处 frame；无空间语义时为 frame:none
├── calibration_revision?    解释 frame/内参所需的标定版本
├── producer                 节点实例 ID + 输出端口 ID
├── lineage[]                直接输入 DataRef 及其角色
└── metadata                 非核心扩展
```

`DataRef` 至少包含 `data_id`；持久化 RunRecord 中还必须能定位所属运行记录。`lineage` 的角色至少区分 `primary`、`auxiliary`、`calibration`。融合节点可有多个 primary 输入；不得用单个 `source_device` 覆盖多相机、多曝光或图像+点云来源。

不同流不能按 `sequence_id` 相等自动配对。一次多输入节点调用实际选择的 DataRef、参考时间、同步质量和迟到/缺失决定由[数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md)中的 `ExecutionInputSet` 记录；本规格只约束输出lineage必须引用真实使用的输入。

约束：

- `coordinate_frame` **不允许为空**。若数据不具空间含义（如标量结果），使用保留值 `frame:none`。
- `metadata` 是**扩展点，不是逃生舱**。凡是所有消费者都需要的字段，必须提升为一等字段并升 Minor；不得长期依赖 metadata 传递核心语义。
- 每个输出必须生成新的 `data_id`，并在自己的 `stream_id` 中分配 `sequence_id`；派生对象**不得冒充输入对象的序号**。
- 单输入派生数据通常以 primary 输入的 `event_time_ns` 为参考时间，并以 `derived` 标注质量；多输入融合必须显式选择参考时间并保留所有直接输入引用。
- `lineage` 至少保证直接来源可追溯；完整传递闭包由 RunRecord 建索引，避免每个热路径对象复制整条祖先链。
- `source_device` 若为了查询便利而提供，只能是可派生的摘要字段，不是来源事实的唯一权威。

---

## 3. 类型定义

> 以下为契约层语义定义。具体 C ABI 结构布局、句柄类型与访问函数在《SDK Interface Specification》中定义，本文只约束语义与不变量。

### 3.1 Image2D

| 属性 | 说明 |
|---|---|
| `width` / `height` | 像素数 |
| `pixel_format` | 见下表 |
| `stride` | 行字节跨度，**允许 > width × bytesPerPixel**（对齐填充） |
| `data` | 逻辑上首行在上，与 §1.2 图像坐标一致；物理 BufferView 由下游规格定义 |

首批像素格式（对齐 GenICam PFNC 命名，降低相机接入与第三方对接成本）：

```text
Mono8  Mono10  Mono12  Mono16
RGB8  BGR8  RGBA8  BGRA8
BayerRG8  BayerGR8  BayerGB8  BayerBG8
Coord3D_C32f（深度）  Confidence32f
```

对齐、平面/交错、打包位深与 CPU/GPU 可映射性由 Buffer/ABI 描述符明确声明。消费者不得从像素格式名称猜测未声明的物理布局。

### 3.2 DepthMap

| 属性 | 说明 |
|---|---|
| `width` / `height` | 深度网格自身分辨率，不要求与任何彩色/灰度图相同 |
| `depth` | `float32`，单位 mm，**NaN = 无效** |
| `confidence` | `float32`，可选，`[0,1]`，**不承担有效性语义** |
| `intrinsics` | 与该深度网格一一对应的投影模型和内参版本 |
| `coordinate_frame` | 通常为 `sensor:<deviceId>` |

深度值语义：**沿光轴的 Z 距离**（不是到光心的欧氏距离）。这一条必须定死——两者在视场边缘差异显著。

DepthMap 与另一幅 Image2D 的对应关系必须使用显式 `ImageMapping`/标定引用表达，包括目标图、映射模型、分辨率和标定版本；不得只在 metadata 写“经过缩放”。没有声明映射，就不承诺逐像素对应。

### 3.3 PointCloud

| 属性 | 说明 |
|---|---|
| `is_organized` | 是否有序 |
| `width` / `height` | organized 时有效；unorganized 时 `height = 1` |
| `points` | `float32 × 3`，单位 mm |
| `normals` | 可选，单位向量 |
| `colors` | 可选，`uint8 × 3`（RGB） |
| `confidence` | 可选，`float32` |

逻辑模型将位置、法向量、颜色、置信度定义为独立可选属性。物理表示可为 SoA、AoS、GPU Buffer 或压缩编码，但 BufferView 必须自描述，且不同表示通过一致性测试产生相同逻辑结果。平台首个 CPU 参考实现可选择 SoA，这不是 Data Contract 的跨生态承诺。

无效点规则见 §1.3。organized 点云的索引与源 DepthMap 像素**必须**保持 `index = row × width + col` 的对应关系。

### 3.4 2D 几何与位姿

```text
PixelPoint2D       x, y                         float64，单位 px
MetricPoint2D      x, y + coordinate_frame      float64，单位 mm
PixelPose2D        x, y, theta                   px, px, rad
MetricPose2D       x, y, theta + frame           mm, mm, rad
Region2D           某一 PixelFrame 中的像素集合
Contour2D          某一 PixelFrame 中的有序 float64 点列 + 闭合标志
```

禁止使用“由 `coordinate_frame` 猜单位”的通用 `Point2D`/`Pose2D`。像素空间和公制空间通过类型区分；二者转换必须显式依赖标定模型。Region2D 的 RLE、位图或其他编码属于序列化/Buffer 规格，逻辑集合运算结果必须与编码无关。

### 3.5 3D 几何与变换

```text
Point3D        float64 x, y, z + frame       （mm）
Pose3D         float64 位置 (mm) + 单位四元数 + frame
Transform      float64 旋转与平移，方向按 T_target_source
```

**旋转的规范交换表示为单位四元数 `(x,y,z,w)`，标量在后**；`q` 与 `-q` 表示同一旋转，比较必须按旋转等价而非逐元素相等。连续轨迹实现可选择符号连续化。对外可提供矩阵与欧拉角转换函数。

写入方必须产生分量有限的单位四元数。接收方对非有限分量或零范数必须明确拒绝；对有限非零但偏离单位长度的输入，是拒绝、显式归一化还是接受，及其数值阈值，必须引用 DC-14 所定义的版本化 `ComparisonProfile`。**在 DC-14 批准前，生产实现不得自行固化 `1e-6` 等隐式容差**；隔离 Spike 使用的局部参数必须标记为非契约测试参数。

> **欧拉角必须显式携带顺序与内外旋标记**（如 `ZYX-intrinsic`）。不写顺序的欧拉角是这个行业里仅次于单位错误的事故来源，尤其在与机器人对接时——不同品牌默认顺序不同。

**数值精度规则**：图像、DepthMap 和大规模 PointCloud 的载荷允许 float32；标定参数、几何基元、测量标量、位姿和变换使用 float64。具体 ABI 可提供显式的低精度载荷变体，但不得无标记地降精度。

### 3.6 结果类型

```text
MeasurementResult   值 + 单位 + 容差 + 判定 + 关联几何
DetectionResult     类别 + 置信度 + 边界框/掩膜 + 关联 Pose
TextResult          文本 + 字符级置信度 + 位置
CodeResult          内容 + 码制 + 四角点 + 质量分级
PassFailResult      OK/NG + 判定依据引用 + 触发的规则
ErrorResult         结构化错误（见总体架构 §10）
```

所有结果类型**必须通过 `data_id` / `lineage` / producer 追溯到产生它的直接输入**。时间和序号用于排序与诊断，不能代替唯一数据标识；不可追溯的结果在现场无法排错。

---

## 4. 数据访问不变量

本文冻结消费者可观察的行为，不冻结某个进程内实现：

| 不变量 | 内容 |
|---|---|
| 不可变性 | 数据对象发布后，其逻辑内容不可原地修改；变换产生新 `data_id` |
| 有限有效期 | 任何视图都有显式有效作用域；作用域结束后的访问必须确定性失败 |
| 自描述 | BufferView 必须声明元素类型、维度、步长、布局、存储域和可访问方式 |
| 边界安全 | 公共边界不暴露无生命周期约束的裸指针；异常不得越过 C ABI |
| 失效检测 | 复用后的旧引用不得读到新对象内容，必须通过代次或等价机制检测 |
| 位置透明 | CPU、共享内存、GPU 等存储域不改变逻辑类型语义；不支持的映射明确失败 |

首个参考实现预计使用 Buffer Handle、引用计数、Map/Unmap 与 generation，但这些函数签名和二进制布局在《SDK Interface Specification》和《Plugin ABI Specification》中冻结。若未来改用租约或集中所有权，只要上述可观察不变量与兼容规则成立，不需要修改 Data Contract Major。

### 4.1 等价与比较语义

“两个结果相同”不得等同于“浮点字节逐位相同”。QiVision 将一致性分为两层：

| 层级 | 判定规则 |
|---|---|
| **结构等价** | 逻辑类型与Schema Major、必需字段、字段含义、lineage拓扑与角色、节点终态和错误码严格一致；测试过程中重新生成的`data_id`、`run_id`、时钟域等按测试向量声明的对应关系比较，不要求字节相等 |
| **数值等价** | 必须引用一个显式、版本化的`ComparisonProfile`；不得使用平台全局隐式epsilon，也不得由测试代码临时猜测容差 |

`ComparisonProfile`至少声明：

```text
ComparisonProfile
├── profile_id / version / content_hash
├── profile_usage: validation | equivalence | both
├── applies_to: logical_type + schema range + field path
├── rule: exact | abs_rel | ulp | domain_specific | statistical
├── abs_tolerance / rel_tolerance / max_ulp?   按rule选择
├── nan / infinity / signed_zero policy
├── collection_order / matching policy
├── rotation / pose comparison policy?
├── quaternion_unit_policy?
│   ├── action: reject | normalize-within-tolerance | accept-within-tolerance
│   └── norm_tolerance
└── determinism_class: bitwise | tolerance | statistical | not_comparable
```

约束：

- 整数、枚举、布尔值、错误码、版本和离散状态默认`exact`；浮点值若未提供Profile，**不能声称数值等价**；
- NaN的有效性语义按DC-6比较；不得把任意NaN与任意数值视为相等；
- 四元数必须按旋转等价比较，`q`与`-q`不能仅因逐元素不同而判失败；位姿可使用平移距离与旋转角误差等领域规则；
- 无序点集、候选集合和检测框必须明确顺序或匹配策略，不能先按数组下标比较再补容差；
- `statistical`只适用于明确声明非确定性的GPU/DNN等结果，必须给样本规模、分布指标和通过规则，不能把单次差异隐藏为“统计等价”；
- `profile_usage`必须与调用场景匹配：DC-12四元数输入合法化只消费`validation|both`；跨平台/跨版本结果比较只消费`equivalence|both`。接收方对非有限或零范数四元数始终拒绝，不能被容差放行；有限非零输入才按`quaternion_unit_policy`处理；
- `not_comparable`只表示“本Profile不产生数值等价结论”，不得计为PASS、不得提高通过率，也不得掩盖结构不等价；调用方必须报告`NO_NUMERIC_CONCLUSION`或等价的非通过终态；
- Profile属于算法/节点Manifest、验收规格或Conformance测试向量的版本化输入。执行或验收开始前，必须绑定`profile_id + version + content_hash`；`content_hash`基于被执行的不可变Profile制品原始字节。结果产生后不得换Profile、放宽容差或改变匹配策略再声称原执行通过；
- 修改Profile不能悄悄改写既有基线，必须产生新version/content_hash，并留下与运行或验收证据的绑定记录。

Gate A的Mock链路首先验证结构等价和ComparisonProfile执行机制；真实算法接入后再由其规格提供字段级Profile。本文不在脱离算法、硬件和精度预算的情况下编造一个全局容差。

---

## 5. 版本与兼容

| 变更类型 | 版本影响 |
|---|---|
| 新增可选字段、新增像素格式、新增结果类型 | Minor |
| 新增必需字段 | **Major** |
| 修改单位、坐标系约定、无效值语义、深度值定义 | **Major** |
| 修改不可变性、有效期或失效检测等可观察数据访问语义 | **Major** |
| 修改结构等价规则或既有ComparisonProfile的语义 | **Major或新Profile版本；不得原地改写** |
| 在 ABI 中新增物理布局或存储域 | 按对应 SDK/Protocol/Plugin ABI 的版本规则处理 |

**数据契约的 Major 变更会级联**到 Platform Protocol、Plugin ABI、录制格式与所有客户集成。因此 DC-1 ~ DC-14 一旦批准，应视同冻结；变更须走架构评审并评估全生态升级成本。

同 Major 内**只允许向后兼容扩展**，消费者必须忽略未知的可选字段。

---

## 6. 一致性测试（Conformance）

**没有一致性测试的规格会在半年内退化为建议。** 本规格必须配套可执行测试，纳入 CI：

| 测试 | 验证内容 |
|---|---|
| 单位一致性 | 已知尺寸标定板测量结果落在 mm 量纲预期区间 |
| 像素中心约定 | 合成图像中已知位置的亚像素边缘，检测结果符合"中心为整数"约定 |
| 坐标系手性 | 合成点云经已知旋转后，轴向与右手系一致；Y 轴方向符合 §1.2 |
| 坐标系原点 | 中心投影模型以投影中心为原点；非中心模型的参考原点/平面可由投影与标定版本唯一恢复，设备原生偏移不只存在于 metadata |
| NaN 传播 | 含无效点的深度图经滤波、转换、拟合后，无效性未丢失、未被 0 替代 |
| organized 索引 | organized 点云 `index = row × width + col` 与源 DepthMap 像素严格对应 |
| organized 无效占位 | 写入方生成 XYZ 全 NaN；读取方将任一非有限位置分量判为无效，并忽略该索引的全部辅助属性 |
| 时间域与顺序 | 同一 `clock_domain_id` 内时间不回退；同一 `stream_id` 内 `sequence_id` 严格递增 |
| 时间质量 | 设备不支持曝光开始时，不得把 host-receive 标注成硬件曝光时间 |
| 时钟映射追溯 | 跨域推导的事件时间引用实际mapping revision；映射更新后旧数据仍可恢复原转换依据 |
| 事件时间语义 | 同一time_quality下可区分曝光、区间采集与接收时刻；滚动快门/线扫缺少temporal model时不得宣称逐行精确同步 |
| 流实例生命周期 | Runtime/Plugin Host重启、设备重连与序号可能复位时生成新stream_id；序号间隔不被误判为特定层丢失 |
| 多输入可追溯 | 图像+点云、双相机等融合结果保留全部直接输入引用及参考时间选择 |
| 坐标森林 | 未标定 frame 可独立存在；不连通 frame 变换明确失败 |
| 变换方向 | `T_target_source` 在已知点和已知旋转上满足列向量公式 |
| 失效引用 | 缓冲复用后使用旧引用，必须返回明确错误而非脏数据 |
| 深度映射 | DepthMap 与不同分辨率 Image2D 只有在显式映射存在时允许像素互查 |
| 精度往返 | float64 几何/标定数据跨语言往返不被静默降为 float32 |
| 四元数合法性 | 非有限或零范数输入被明确拒绝；归一化策略与容差只能来自已登记的版本化验证规则 |
| 编译约束 | CI 检查未启用破坏 NaN 语义的快速数学选项 |
| 跨语言往返 | C++ / C# / Python 绑定读写同一缓冲，数值与语义一致 |
| 等价判定 | 结构字段按严格规则比较；浮点、旋转、集合和非确定性结果只能按已登记ComparisonProfile比较 |
| Profile防绕 | Profile在结果前绑定ID/版本/内容哈希；结果后调宽容差不能改写原结论；not_comparable不产生PASS |
| Profile用途 | 四元数输入验证只接受validation/both，结果等价只接受equivalence/both；非有限与零范数始终拒绝 |

---

## 7. 决策批准清单

以下14项已经逐项批准并视同冻结，变更须走架构评审。`批准`列只是索引，规范性范围、不可变候选哈希和条件以链接的Decision Record为准；Reviewer PASS或推荐值不构成批准。完整Data Contract入口条件已满足，但不单独解除DM、其他契约和Gate A的其余入口条件。

| # | 决策项 | 推荐值 | 批准 |
|---|---|---|---|
| DC-1 | 物理长度单位 | 具有物理长度量纲的契约字段固定 mm，不可配置；像素与角度分别归 DC-3、DC-2 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-2 | 角度单位 | 契约层弧度，UI 显示度 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-3 | 2D 图像坐标原点 | 像素中心为整数，X 右 Y 下 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-4 | 3D 相机坐标系 | 右手系，X 右 Y 下 Z 沿光轴向前；中心投影原点为光心，非中心模型显式声明参考原点/平面 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-5 | 坐标系关系与变换 | 有根森林；`world` 可选；`T_target_source` + 列向量 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-6 | 深度无效值 | NaN 唯一权威；Confidence 独立 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-7 | 点云无效点 | unorganized 不含；organized 写 XYZ 全 NaN，读取时任一位置分量非有限即无效，辅助属性忽略 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-8 | 深度值语义 | 沿光轴 Z 距离，非欧氏距离 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-9 | 权威时钟 | 主机单调钟 + clock domain；UTC与设备原始时间可选并存；跨域推导引用不可变ClockMapping | ☑ [DR-DC-T-001](./decisions/DR-DC-T-001.md) |
| DC-10 | 采集时间语义 | 时间质量与事件语义分离；全局快门目标曝光开始；滚动快门/线扫显式TemporalModel；禁止伪造 | ☑ [DR-DC-T-001](./decisions/DR-DC-T-001.md) |
| DC-11 | 数值精度 | 载荷可 float32；标定、几何、测量与变换 float64 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-12 | 旋转与变换表示 | 有限单位四元数 `(x,y,z,w)`；欧拉角显式顺序；方向显式；归一化容差依赖 DC-14 | ☑ [DR-DC-S-001](./decisions/DR-DC-S-001.md) |
| DC-13 | 来源追踪 | 新data_id + producer + 多输入lineage；stream_id标识流实例，重启/重连新建；序号流内递增但不要求连续 | ☑ [DR-DC-T-001](./decisions/DR-DC-T-001.md) |
| DC-14 | 等价与容差 | 结构等价严格；Profile预绑定ID/版本/哈希并区分验证/等价用途；not_comparable不算PASS；无全局隐式容差 | ☑ [DR-DC-T-001](./decisions/DR-DC-T-001.md) |

---

## 8. 设备能力不足时的处理原则

**契约由平台定义，设备适配契约——不得反过来由某个设备的能力决定契约。** 任何设备接入时若无法直接满足本规格，处理顺序是：

1. **由 Device Plugin 转换**。设备输出欧氏距离 → 插件转为沿光轴 Z；设备用 m → 插件转 mm；设备用左手系 → 插件转右手系。转换成本由插件承担，不外溢。
2. **无法精确满足目标语义时，诚实声明实际语义与质量**。例如设备只能报告接收时刻，就标为 `host-receive`；只有设备报告曝光结束且曝光时长可信时，才可推导曝光开始，并标为 `device-derived` 与相应 `uncertainty_ns`。
3. **仍无法满足的，声明为不支持该字段**，由消费者按可选字段缺失处理——而不是填一个看起来合理的假值。

**禁止**为迁就某个具体设备而放宽契约、增加可配置开关或引入设备专用分支。这类妥协会从一个设备扩散到整个生态，最终使契约失去约束力。

---

## 9. 本规格未覆盖、需在下游规格定义的内容

- DataObject发布生命周期、DataRef/BufferRef/ArtifactRef、资源池隔离、RunRecord/Recording/Catalog/Retention/Replay → [《数据模型与数据管理架构》](./QiVision_数据模型与数据管理架构_v0.1.md)
- C ABI 的具体结构布局、句柄类型与函数签名 → 《SDK Interface Specification》
- Buffer 对齐、SoA/AoS、Map/Unmap、引用计数与 generation 机制 → 《SDK Interface Specification》与《Plugin ABI Specification》
- 数据在 Platform Protocol 上的序列化与共享内存布局 → 《Platform Protocol Specification》
- 插件侧的 Buffer 访问接口 → 《Plugin ABI Specification》
- 录制包中数据的持久化格式与迁移 → 《Recording Format Specification》

**这些下游规格必须引用Data Contract v1.0并完成各自的机器编码、版本规则和Conformance；Data Contract获批不替代它们自身的批准，也不单独授权消费者生产实现。**

---

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 等价语义修订 | 新增DC-14，区分结构等价与数值等价；以版本化ComparisonProfile定义浮点、旋转、集合与非确定性结果的比较，禁止平台全局隐式容差 |
| v0.1 DC-S审批前澄清 | 收窄DC-1到物理长度量纲；补中心/非中心投影原点；完成organized点云无效占位；定义四元数非法输入并登记DC-12到DC-14的容差依赖 |
| v0.1 DC-S批准索引修订 | 发布DR-DC-S-001，冻结DC-1～8、DC-11～12；DC-T四项和完整Data Contract v1.0继续保持未批准 |
| v0.1 DC-T审批前澄清 | 增加ClockMappingRef、event_time_semantics与非均匀采集TemporalModel；定义stream实例重启规则；ComparisonProfile增加预绑定哈希、用途、四元数策略与not_comparable非通过语义 |
| v1.0 | DR-DC-S-001与DR-DC-T-001完成DC-1～DC-14逐项批准；发布唯一当前权威语义快照，具体ABI、协议编码与下游契约继续独立演进和批准 |
| v0.1 修订 | 修复开工前一致性问题：时间增加时钟域、质量和真实语义；DataHeader支持多输入来源；坐标关系改为允许未标定系统的有根森林并固定变换方向；分离逻辑语义与ABI/内存布局；区分像素/公制2D类型并冻结精度；DepthMap不再绑定其他图像分辨率 |
| v0.1 | 首版草案。将总体架构 D7 的待定语义展开为可批准决策，各附可选方案、推荐值、理由与选错代价；定义 DataHeader、核心类型语义、内存所有权、版本规则与一致性测试清单 |
