# QiVision 模块边界与依赖规则

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | 开工准备基线 · 随契约评审修订 |
| 日期 | 2026-08-12 |
| 性质 | 长期工程治理文档，不承载排期与负责人 |
| 上游文档 | [总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md) |
| 配套文档 | [AI 协作开发与审查规范](./QiVision_AI协作开发与审查规范_v0.1.md) · [Gate A 实施准备](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md) |

---

## 1. 目的

总体架构中的“六层逻辑结构”解释平台职责，本文件把它落成可以独立构建、独立测试、独立审查的工程模块。模块边界同时服务于人类团队和 AI Agent，不为某个模型或工具定制业务架构。

**核心规则**：模块不是文件夹别名。只有同时具备公开边界、独立构建目标、允许/禁止依赖、独立测试入口和明确生命周期的单元，才是正式模块。

本文件不定义具体类名、函数签名和每项任务的负责人；这些分别属于契约规格、模块 `MODULE.md` 和执行任务包。

---

## 2. 模块成立的判据

正式模块必须回答以下问题：

1. 它提供什么能力，明确不提供什么？
2. 它唯一允许被外部使用的 API/消息/Schema 是什么？
3. 它可以依赖哪些模块，禁止依赖哪些模块？
4. 谁创建、启动、停止、取消和销毁它？
5. 线程安全、内存所有权、错误和超时语义是什么？
6. 它能否在不启动整个平台的情况下构建和运行核心测试？
7. 一个实现任务能否限制在该模块目录和预先声明的测试目录内？

缺少其中任何一项，就先作为模块内部命名空间，不建立新的公共边界。禁止把每个类、每个节点或每个插件都包装成独立“微模块”。

---

## 3. 建议单仓库结构

```text
QiVisionPlatform/
├── AGENTS.md
├── docs/
│   ├── architecture/
│   ├── contracts/
│   ├── modules/
│   ├── adr/
│   ├── gates/
│   └── work-items/
├── contracts/
│   ├── data/
│   ├── platform-protocol/
│   ├── workflow/
│   ├── project-schema/
│   └── plugin/
├── runtime-cpp/
│   ├── base/
│   ├── buffer/
│   ├── workflow-engine/
│   ├── protocol-server/
│   ├── preview-service/
│   ├── plugin-host/
│   ├── adapters/
│   └── host/
├── studio-dotnet/
│   ├── platform-client/
│   ├── domain/
│   ├── shell/
│   ├── workflow-editor/
│   ├── property-editor/
│   ├── viewer2d/
│   └── viewer3d-host/
├── viewer-native/
│   ├── core/
│   ├── transport/
│   └── backends/
├── data-services-cpp/
│   ├── artifact-store/
│   ├── run-store/
│   ├── recording/
│   ├── catalog/
│   └── retention/
├── operator/
│   ├── gateway/
│   └── web/
├── sdk/
│   ├── cpp/
│   ├── dotnet/
│   ├── c/
│   └── python/
├── plugins/
│   ├── replay-source/
│   ├── mock-process/
│   ├── result-sink/
│   └── qivision-algorithm-adapter/
├── tools/
│   └── qivision-devicectl/
├── tests/
│   ├── contract/
│   ├── conformance/
│   ├── integration/
│   ├── compatibility/
│   ├── fault-injection/
│   └── performance/
└── packaging/
```

第一阶段保持单仓库和清晰构建目标。目录隔离不能替代 CMake target、.NET project reference、头文件可见性和 CI 依赖检查。

---

## 4. 五项契约模块

五项契约均为**单一权威源**。规范 Markdown 解释语义，机器可读 Schema/IDL/公共头和 Conformance Tests 执行语义。

| ID | 模块 | 权威内容 | 不包含 |
|---|---|---|---|
| C-DATA | [Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md) | 类型、单位、坐标、时间、来源追踪、数据访问不变量；DC-1～DC-14已批准 | C ABI 布局、共享内存编码、Viewer 类型 |
| C-PROTOCOL | [Platform Protocol](./QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md) | 服务面、会话、能力协商、错误、命令和事件语义；Gate A最小范围由DR-PROTOCOL-GATEA-001批准 | WPF ViewModel、Runtime 内部调用 |
| C-WORKFLOW | [Workflow Contract](./QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md) | 节点、端口、DAG、状态、取消、超时、重试语义；Gate A最小范围由DR-WORKFLOW-GATEA-001批准 | 节点画布控件、具体算法 |
| C-PROJECT | [Project/Recipe Contract](./QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md) | Project、Recipe、资源引用、迁移和部署包语义；Gate A最小范围由DR-PROJECT-GATEA-001批准 | UI 布局私有状态、厂商 SDK 对象 |
| C-PLUGIN | Plugin Contract | Manifest、SPI、能力注册、生命周期、信任与隔离语义 | Runtime 私有类、任意第三方库类型 |

### 4.1 契约变更所有权

- 同一契约在任一时刻只能有一个指定修改者；多个 Agent 可并行分析，但不得并行写同一契约。
- 契约实现 Agent 无权顺手修改契约来迁就实现；必须提出 ADR/RFC，由契约评审单独批准。
- 生成代码由 Schema/IDL 产生，禁止手工修改生成文件。
- 契约冻结后，消费者模块只能依赖带版本的发布快照，不依赖某个未评审草稿分支。

---

## 5. Runtime 模块

| ID | 模块 | 职责 | 允许的核心依赖 |
|---|---|---|---|
| R-BASE | Runtime Base | 状态码、日志、指标、时钟、ID、取消原语 | 基础库；不得依赖业务模块 |
| R-BUFFER | Buffer Service | BufferView、租用/映射、失效检测、CPU/共享内存存储域、跨进程Lease会话与隔离回收 | C-DATA、R-BASE |
| R-WORKFLOW | Workflow Engine | DAG校验、调度、节点生命周期、取消/超时、Run上下文、多输入ExecutionInputSet | C-DATA、C-WORKFLOW、R-BASE、R-BUFFER |
| R-PROTOCOL | Protocol Server | Platform Protocol 服务端、会话与能力协商、DTO 映射 | C-PROTOCOL、R-BASE；通过应用端口调用 Workflow |
| R-PREVIEW | Preview Service | 订阅公开DataPublicationPort，按Capability/ROI/点预算生成可丢弃预览并发布到注入的PreviewSink | C-DATA、C-WORKFLOW观察端口、R-BASE、R-BUFFER、公开PreviewSink接口；不得依赖具体Transport |
| R-PLUGIN | Plugin Host | 发现、校验、装载、隔离 Host、插件生命周期和能力目录 | C-PLUGIN、C-DATA、R-BASE、R-BUFFER |
| R-ADAPTER | Adapters | QiVision C ABI、设备、通信等公开插件适配实现 | Public Plugin SDK；各自私有依赖厂商 SDK |
| R-HOST | Runtime Host | Debug/Production 两种组合根、配置、服务生命周期 | 允许组合所有 Runtime 模块 |

强制规则：

- `R-HOST` 是组合根；其他 Runtime 模块不得反向依赖它。
- `R-PROTOCOL` 不直接调用具体节点或算法，通过应用端口提交命令。
- `R-PREVIEW` 不进入 Workflow 执行语义，不修改权威数据，不得因 Viewer 未连接或过慢而反压生产流程。
- `R-WORKFLOW` 不引用相机、PLC、QiVision 算法库和插件实现。
- `R-WORKFLOW` 不得用不同stream的sequence_id直接配对；多输入选择策略、同步质量和实际DataRef必须进入ExecutionInputSet/RunRecord。
- `R-WORKFLOW`只通过C-WORKFLOW的DataPublicationPort暴露输出观察事实，不依赖R-PREVIEW或D-RECORDING具体实现；调度线程上的发布动作必须有界、非阻塞，不得内联调用订阅者工作或执行复制/LOD/压缩/IPC/磁盘I/O。
- `R-ADAPTER` 不得访问 Runtime 私有头；它必须像第三方插件一样只依赖候选公开 SDK。
- `R-BUFFER` 不得只凭心跳超时推进generation并复用跨进程Lease；超时先停止续租并隔离，确认持有进程死亡/被终止且映射关闭后才可回收。默认隔离插件使用独立Plugin Staging/会话导出区，不跨进程钉住Production Pool。
- R-BASE 不得逐步演变成无边界的 `common/utils`。新增内容必须证明被至少两个模块需要且语义稳定。

---

## 6. Studio 模块

| ID | 模块 | 职责 | 允许的核心依赖 |
|---|---|---|---|
| S-CLIENT | Platform Client | 协议连接、重连、命令、订阅、能力协商 | C-PROTOCOL 生成 DTO；不得依赖 WPF |
| S-DOMAIN | Studio Domain | 项目编辑模型、命令、验证、Undo/Redo 抽象 | C-PROJECT、C-WORKFLOW；不得依赖具体 View |
| S-SHELL | Studio Shell | Dock、菜单、文档宿主、会话组合 | S-CLIENT、S-DOMAIN 和 View 模块 |
| S-EDITOR | Workflow/Property Editors | 节点画布、属性编辑、Schema 驱动表单 | S-DOMAIN；通过接口使用 S-CLIENT |
| S-VIEW2D | Viewer2D | 图像、ROI、Overlay、交互映射 | C-DATA 的客户端逻辑类型、S-CLIENT |
| S-VIEW3D-HOST | Viewer3DHost | WPF Dock 宿主、生命周期、输入命令、状态与小型选择事件 | S-DOMAIN、S-CLIENT、V3D-CORE 公共宿主接口 |

强制规则：

- S-CLIENT 必须能由 CLI 测试和非 WPF 客户端复用。
- ViewModel 和 UI 控件不进入 Platform Protocol、Project Schema 和 Runtime。
- Studio 不加载算法 DLL、设备 SDK 或原生插件。
- Viewer 只负责显示/交互转换，不定义平台坐标、单位和无效值语义。
- WPF Viewer3DHost 不创建逐点 ViewModel/Visual/Geometry，不解码完整点云；重型 3D 由 V3D-CORE 承担。
- 商业 Dock/画布控件必须包在 Adapter 内，不拥有项目模型与 Undo/Redo 语义。

---

## 7. Viewer 与 Preview Data Plane 模块

| ID | 模块 | 职责 | 允许的核心依赖 |
|---|---|---|---|
| V3D-CORE | Viewer3D.Core | 原生 GPU Buffer、渲染、相机、LOD、Picking 和 3D Overlay | C-DATA 客户端语义、V3D-TRANSPORT；不得依赖 WPF/Runtime 私有头 |
| V3D-TRANSPORT | Viewer3D.Transport | 本机共享内存/描述符、远程 LOD 数据面、快照有效期和背压 | C-DATA、协议能力描述、公开 Buffer/Transport 接口 |

强制规则：

- V3D-CORE 与 V3D-TRANSPORT 是宿主中立模块，不属于 Studio，也不进入 Runtime Core。
- Runtime 只通过 R-PREVIEW 和公开数据面发布可丢弃预览。
- R-PREVIEW 是 Runtime Host 可选组合的应用服务，只依赖公开PreviewSink；Platform Protocol Preview适配器与V3D-TRANSPORT服务端都可以实现该接口。
- R-PREVIEW 使用非阻塞短租约和独立 Preview Pool；压缩、IPC、Viewer等待不得持有 Production Buffer 租约。
- generation 只检测已经安全释放的陈旧引用，不得强制撤销仍在读取的合法内存；跨进程超时本身不构成安全释放证明。

### 7.1 进程级依赖导航图

```plantuml
@startuml
' UML 2.0 component diagram
title 7.1 进程级依赖导航图
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "五项 Contracts（含 C-PROTOCOL · C-DATA）" as CONTRACTS
package "Studio 进程" as STUDIOPROC {
  component "S-CLIENT" as SCLIENT
  component "S-DOMAIN / S-SHELL / S-EDITOR" as SDOMAIN
  component "S-VIEW3D-HOST" as VHOST
}
package "宿主中立模块" as NEUTRAL {
  component "V3D-TRANSPORT" as VTRANS
  component "V3D-CORE" as VCORE
}
package "Runtime 进程" as RTPROC {
  component "R-BASE" as RBASE
  component "R-BUFFER" as RBUFFER
  component "R-PROTOCOL" as PROTO
  component "R-PREVIEW" as PREVIEW
}

CONTRACTS --> SCLIENT
CONTRACTS --> VTRANS
CONTRACTS --> PROTO
CONTRACTS --> PREVIEW
SCLIENT --> SDOMAIN
VTRANS --> VCORE
VCORE --> VHOST
RBASE --> PROTO
RBASE --> PREVIEW
RBUFFER --> PREVIEW
@enduml
```

> **阅读说明**　**本图只表达构建期依赖，不表达运行期数据流。箭头方向与 §10 权威 DAG 一致，由「被依赖方」指向「依赖方」**——`A --> B` 读作「B 依赖 A」。每条边都逐条对应 §10 的一条边，**不使用聚合节点概括依赖集合不同的模块**：`CONTRACTS --> PCLIENT`、`PCLIENT --> STUDIO`、`CONTRACTS --> VTRANS`、`VTRANS --> VCORE`、`VCORE --> STUDIO`、`CONTRACTS --> PROTOCOL`、`CONTRACTS --> PREVIEW`、`BASE --> PROTOCOL`、`BASE --> PREVIEW`、`BUFFER --> PREVIEW`。
>
> 本图只表达三件事：`S-CLIENT` 与 `R-PROTOCOL` **之间没有构建依赖**，两侧各自依赖 Platform Protocol 契约，跨进程交互只发生在契约语义上；`V3D-CORE` 与 `V3D-TRANSPORT` 是**宿主中立模块**，既不属于 Studio 也不进入 Runtime Core，且按上表 `V3D-CORE` 依赖 `V3D-TRANSPORT`，不是相反；`R-PROTOCOL` 只依赖 `R-BASE`，而 `R-PREVIEW` 依赖 `R-BASE` 与 `R-BUFFER`——两者的基础依赖集合不同，因此分别画出。图中未出现的 Runtime 模块（如 `R-WORKFLOW`、`R-PLUGIN`、`R-HOST`）不代表它们不存在，只代表本图不涉及；完整依赖见 §10。
>
> **预览数据面的运行期方向不在本图内。** 按上方规则，`R-PREVIEW` 只依赖公开 `PreviewSink`，Platform Protocol Preview 适配器与 `V3D-TRANSPORT` 服务端都可以实现该接口；控制面与数据面的分离见《总体架构设计 v0.4》§8。**规范性依赖以上方表格的「允许的核心依赖」列与强制规则为准**；模块间完整依赖 DAG 见 §10，本图不重复其内容。图中不表达渲染后端、宿主形态或线程模型——D8-A责任边界已批准，D8-B宿主形态与性能结论仍待实测。

---

## 8. 数据持久化与管理模块

完整生命周期规则见[数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md)。初期模块可与 Runtime 同进程部署，但边界必须允许未来独立服务化。

| ID | 模块 | 职责 | 明确不做 |
|---|---|---|---|
| D-ARTIFACT | Artifact Store | 不可变载荷、checksum、Manifest提交、内容寻址 | Run业务语义、查询UI |
| D-RUNSTORE | RunRecord Store | Started/事件/终态、lineage与Artifact引用、ExternalEffect/effect journal完整性、incomplete恢复 | 图像/点云大BLOB |
| D-RECORDING | Recording Service | 策略判定、独立Staging、分块/索引提交、Required Evidence缺口事实 | 隐式阻塞Workflow、静默丢失 |
| D-CATALOG | Data Catalog | 可重建元数据索引、分页查询 | 热路径路由、直接拥有Artifact文件 |
| D-RETENTION | Retention Service | Retention Class、水位、Tombstone、安全清理；消费经OD-1批准的GC策略 | 修改Run结果、绕过引用图删除、在OD-1前假装GC算法已冻结 |

强制规则：

- 不建设跨热路径、持久化和查询的全局 `DataManager` 单例。
- RunRecord/Catalog 只存摘要和 DataRef/ArtifactRef，不嵌入大载荷。
- Production、Preview、Recording Staging及按需Plugin/Export Session的预算、队列和指标隔离。
- Required Recording 失败与 Best-effort 缺失具有不同、显式的 Run/Job 语义。
- D-RECORDING只订阅C-WORKFLOW的DataPublicationPort和公开Buffer能力，不读取R-WORKFLOW私有状态。
- PLC/机器人等Actuation Result走内存内有界Deadline路径，不等待D-RUNSTORE、D-RECORDING或D-ARTIFACT；结果通知和Durable Outbox是并行非关键路径。persist-before-actuate只能由已批准产品策略显式启用。
- Sink/Plugin返回的确认必须声明`none/transport/command_accepted/physical_effect`语义；发送后确认丢失记录`unknown`，不盲目重发。Actuation可能已生效且Required Recording失败时，D-RUNSTORE发布`RequiredEvidenceGapAfterActuation`，Project/Job Policy决定停线、隔离或人工处置。
- Catalog 可从 RunRecord/Artifact Manifest 重建，不是 Artifact 内容的唯一真相。
- 插件不得访问这些模块的私有数据库表或存储根目录。

---

## 9. SDK、Operator、工具与插件边界

| ID | 模块 | 规则 |
|---|---|---|
| P-SDK | Platform SDK | C++/.NET 等语言包装同一 Platform Protocol 语义，不调用算法 C ABI |
| P-PLUGIN-SDK | Plugin SDK | 公开 SPI、Manifest、Buffer 访问和测试工具，不暴露 Runtime 私有类型 |
| P-ALGO-SDK | Algorithm SDK | 现有 `qivision_c`，与 Platform SDK 是不同产品 |
| O-GATEWAY | Operator Gateway | Runtime 权限、认证、审计与会话边界；不进入 Workflow Engine |
| O-WEB | Operator Web HMI | 生产操作与状态界面；只通过O-GATEWAY或公开Platform Client语义访问Runtime，不承载工作流执行逻辑 |
| T-DEVICECTL | devicectl | 跨平台设备诊断客户端；复用非 WPF Platform Client/诊断接口 |
| PLUG-* | 具体插件 | 五类插件之间不直接依赖；经契约或 Runtime 协调 |

语言 SDK 的行为测试必须来自共同的语言无关测试向量。不得让不同语言 SDK 各自解释错误、超时或版本协商。

### 9.1 插件与第三方 SDK 边界导航图

```plantuml
@startuml
' UML 2.0 component diagram
title 9.1 插件与第三方 SDK 边界导航图
skinparam shadowing false
skinparam componentStyle uml2
package "Runtime Core 侧：厂商类型与算法私有 C++ 类型不得进入" as CORESIDE {
  component "R-BASE" as RBASE
  component "R-BUFFER" as RBUFFER
  component "R-PLUGIN：发现 · 校验 · 装载 · 隔离 Host" as PLUGHOST
}
component "Plugin SDK 边界：公开 SPI · Manifest · Buffer 访问\n不暴露 Runtime 私有类型" as PLUGSDK
package "实现方：公开 SDK 之上的同级实现，彼此不直接依赖" as IMPLSIDE {
  component "设备 / 通信适配（R-ADAPTER）" as DEVADAPT
  component "QiVision 算法适配（R-ADAPTER）" as ALGOADAPT
  component "第三方能力插件" as CAPPLUG
}
package "各自私有依赖：不得越过 Plugin SDK 边界上浮" as PRIVSIDE {
  component "厂商 SDK 与驱动" as VENDOR
  component "Algorithm SDK：qivision_c" as ALGOABI
  component "第三方私有引擎" as ENGINE
}

RBASE --> PLUGHOST
RBUFFER --> PLUGHOST
PLUGSDK --> PLUGHOST
PLUGSDK --> DEVADAPT
PLUGSDK --> ALGOADAPT
PLUGSDK --> CAPPLUG
VENDOR --> DEVADAPT
ALGOABI --> ALGOADAPT
ENGINE --> CAPPLUG
@enduml
```

> **阅读说明**　**箭头方向与 §10 权威 DAG 一致，由「被依赖方」指向「依赖方」**——`A --> B` 读作「B 依赖 A」。**禁令在本图中由分组标题承载，不由箭头承载**，因此图中没有任何一条线代表被禁止的方向。图中不使用聚合节点：`R-PLUGIN` 的基础依赖按 §10 只有 `BASE --> PLUGINHOST` 与 `BUFFER --> PLUGINHOST` 两条，因此只画 `R-BASE` 与 `R-BUFFER`；`R-WORKFLOW`、`R-PROTOCOL` 与插件边界无关，不出现在本图，也不因此被暗示为 `R-PLUGIN` 的依赖。
>
> 本图只表达一条主干：**三类实现是公开 Plugin SDK 之上的同级实现，不存在「第三方插件必须经过 R-ADAPTER」这种从属关系。** 上表 `R-ADAPTER` 行明确它「像第三方插件一样只依赖候选公开 SDK」，`qivision_c` 由 QiVision 算法适配消费，而不是每个算法插件都消费它。三条私有依赖分别是：设备适配到厂商 SDK、QiVision 算法适配到 `qivision_c`、第三方能力插件到自己的私有引擎。
>
> `Algorithm SDK`（`qivision_c`）与 `Platform SDK` 是**不同产品**，见上表 `P-ALGO-SDK` 与 `P-SDK` 两行；`PLUG-*` 行规定五类插件之间不直接依赖，经契约或 Runtime 协调。**完整禁止依赖清单以 §10 末尾的文本块为准，模块级依赖以 §10 的 DAG 为准。五类插件的定义与信任分级不在本文档，属第三方插件体系设计专题。**

---

## 10. 允许依赖方向

```plantuml
@startuml
' UML 2.0 component diagram
title 10. 允许依赖方向
skinparam shadowing false
skinparam componentStyle uml2
component "五项 Contracts" as CONTRACTS
component "R-BASE" as BASE
component "R-BUFFER" as BUFFER
component "R-WORKFLOW" as WORKFLOW
component "R-PLUGIN" as PLUGINHOST
component "R-PROTOCOL" as PROTOCOL
component "R-PREVIEW" as PREVIEW
component "R-HOST 组合根" as HOST
component "S-CLIENT / Platform SDK" as PCLIENT
component "Studio Domain + Views" as STUDIO
component "V3D-TRANSPORT" as VTRANS
component "V3D-CORE" as VCORE
component "D-ARTIFACT" as DART
component "D-RUNSTORE" as DRUN
component "D-RECORDING" as DREC
component "D-CATALOG" as DCAT
component "D-RETENTION" as DRET
component "公开 SDK 上的插件/Adapters" as ADAPTERS

CONTRACTS --> BASE
CONTRACTS --> BUFFER
CONTRACTS --> WORKFLOW
CONTRACTS --> PLUGINHOST
CONTRACTS --> PROTOCOL
BASE --> BUFFER
BASE --> WORKFLOW
BUFFER --> WORKFLOW
BASE --> PLUGINHOST
BUFFER --> PLUGINHOST
BASE --> PROTOCOL
CONTRACTS --> PREVIEW
BASE --> PREVIEW
BUFFER --> PREVIEW
WORKFLOW --> HOST
PLUGINHOST --> HOST
PROTOCOL --> HOST
PREVIEW --> HOST
CONTRACTS --> PCLIENT
PCLIENT --> STUDIO
CONTRACTS --> VTRANS
VTRANS --> VCORE
VCORE --> STUDIO
CONTRACTS --> DART
CONTRACTS --> DRUN
CONTRACTS --> DREC
DART --> DREC
BUFFER --> DREC
DART --> DRUN
DART --> DCAT
DRUN --> DCAT
DART --> DRET
DRUN --> DRET
DCAT --> DRET
DART --> HOST
DRUN --> HOST
DREC --> HOST
CONTRACTS --> ADAPTERS
ADAPTERS --> PLUGINHOST
@enduml
```

图表示依赖方向，不表示运行时数据流。构建系统必须拒绝以下反向依赖：

```text
Contracts → Runtime/Studio/厂商库
Runtime Core → WPF/.NET/具体设备/具体算法库
Studio → 厂商 SDK/qivision_c/Plugin binary
Plugin A → Plugin B
Public SDK → Runtime private headers
Workflow Engine → Operator Gateway/PLC/MES
Viewer3D.Core → Runtime private headers/算法 ABI/设备 SDK
Viewer3DHost → 逐点托管对象集合
R-PREVIEW → WPF/Viewer3D.Core/Workflow 私有状态
D-RUNSTORE/D-CATALOG → 图像或点云大BLOB
D-RECORDING → Workflow私有状态/Preview Pool/无界队列
D-CATALOG/D-RETENTION → Artifact Store私有文件或私有数据库表
```

### 10.1 禁止依赖方向导航图

```plantuml
@startuml
' UML 2.0 component diagram
title 10.1 禁止依赖方向导航图
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "五项 Contracts" as CONTRACTS
component "Runtime Core" as RCORE
component "Studio" as STUDIO
component "Public SDK" as PUBSDK
component "WPF / .NET" as WPF
component "厂商设备 SDK 与驱动" as VENDOR
component "具体算法库：qivision_c 等" as ALGOLIB
component "Plugin binary" as PLUGINBIN
component "Runtime private headers" as RTPRIV
component "Plugin A" as PLUGA
component "Plugin B" as PLUGB

CONTRACTS ..> RCORE : <<forbidden>> 🔴 不得依赖
CONTRACTS ..> STUDIO : <<forbidden>> 🔴 不得依赖
CONTRACTS ..> VENDOR : <<forbidden>> 🔴 不得依赖
RCORE ..> WPF : <<forbidden>> 🔴 不得依赖
RCORE ..> VENDOR : <<forbidden>> 🔴 不得依赖
RCORE ..> ALGOLIB : <<forbidden>> 🔴 不得依赖
STUDIO ..> VENDOR : <<forbidden>> 🔴 不得依赖
STUDIO ..> ALGOLIB : <<forbidden>> 🔴 不得依赖
STUDIO ..> PLUGINBIN : <<forbidden>> 🔴 不得依赖
PUBSDK ..> RTPRIV : <<forbidden>> 🔴 不得依赖
PLUGA ..> PLUGB : <<forbidden>> 🔴 不得依赖
@enduml
```

> **⚠️ 箭头方向说明（与上方 DAG 相反，务必先读这一段）**
>
> 本图的箭头方向与**上方文本块**一致：`X ⇢ Y` 读作「**X 不得依赖 Y**」，箭头由**禁止的依赖方**指向**被依赖方**。这与本节开头 §10 的权威 DAG **方向相反**——那张图由「被依赖方」指向「依赖方」。两张图相邻但约定相反，是因为各自忠实于所概括的对象；判断依赖是否合法时，允许方向看 §10 的 DAG，禁止方向看本图上方的文本块。
>
> **阅读说明**　本图是上方文本块中若干条禁令的导航摘要，**只覆盖 11 条代表性禁令，不是完整清单**。**完整且规范的禁止依赖清单以上方文本块为准**（其中还包括 `Workflow Engine → Operator Gateway/PLC/MES`、`Viewer3D.Core → Runtime private headers/算法 ABI/设备 SDK`、`Viewer3DHost → 逐点托管对象集合`、`R-PREVIEW → WPF/Viewer3D.Core/Workflow 私有状态`、`D-RUNSTORE/D-CATALOG → 图像或点云大 BLOB`、`D-RECORDING → Workflow 私有状态/Preview Pool/无界队列`、`D-CATALOG/D-RETENTION → Artifact Store 私有文件或私有数据库表` 等条目）。
>
> 图中所有连线都是**被禁止的方向**；本图不表达任何允许的依赖。`Contracts ⇢ Runtime / Studio / 厂商库`、`Runtime Core ⇢ WPF/.NET/具体设备/具体算法库`、`Studio ⇢ 厂商 SDK/qivision_c/Plugin binary` 三组与 `AGENTS.md`「Architecture invariants」中「WPF、厂商 SDK、算法内部不进入 Runtime Core 与长期契约」一致。本图 11 条连线与上方文本块的逐条对应关系由 `artifacts/evidence/WI-DOC-VIS-001/check_forbidden_edges.py` 机械断言，并同时断言反向不成立。

---

## 11. 跨模块交互规则

跨模块只允许四种形式：

1. 带版本的公开 API/ABI；
2. 带版本的消息或 Schema；
3. 由组合根注入的窄接口；
4. 测试专用接口，且不进入生产发布物。

禁止：

- 读取其他模块私有数据库表或内部文件；
- 通过全局单例绕过依赖声明；
- 把内部 C++ 类型塞入 `void*` 后伪装成公共接口；
- 共享可变容器并依赖调用顺序；
- 通过 metadata 长期传递应进入正式契约的核心字段；
- 为赶通参考应用临时建立 Studio → Runtime 私有接口。

---

## 12. 每个模块必须具有的 `MODULE.md`

`MODULE.md` 至少包含：

- 目的与非目标；
- 公共接口和契约版本；
- 允许与禁止依赖；
- 生命周期、线程、取消、错误和所有权；
- 构建目标与测试命令；
- 性能/资源预算或待测基线；
- 兼容与迁移责任；
- Agent 默认可写目录；
- 完成定义与未决问题。

模板见 [MODULE Template](./templates/QiVision_MODULE_TEMPLATE.md)。模块文档描述稳定事实，不记录某次任务的过程日志。

---

## 13. AI Agent 的写入所有权

- 一个工作项只有一个 Builder；同一时间一个文件只能属于一个活动工作项。
- Builder 默认只能写目标模块、对应单元测试和明确列出的生成输入。
- `contracts/**`、公共头、IDL、Schema、包清单和构建根文件属于受保护写集，任务包未明确授权时禁止修改。
- 集成 Agent 可以处理组合根和集成测试，但不得借集成之名重写模块内部实现。
- Reviewer 第一轮只读；发现问题返回证据，由原 Builder 修复。只有任务明确转为“Reviewer 代修”后才能更换所有者。
- 两个 Builder 需要修改同一文件时，任务尚未正确拆分，先回到主 Agent 重排依赖。

---

## 14. 架构适应性检查

代码仓库建立后，CI 至少自动执行：

| 检查 | 目标 |
|---|---|
| CMake target 依赖审计 | Runtime Core 不链接厂商库、UI 或 Adapter |
| .NET project reference 审计 | S-CLIENT 无 WPF 依赖，Domain 不依赖 View |
| Public header include 检查 | Plugin/SDK 示例无法包含 private 头 |
| ABI checker | 公共 C ABI 的破坏性变化必须被发现 |
| Schema compatibility | 同 Major 的旧样本仍可读取或给出规定诊断 |
| Forbidden symbol/import | Studio 不加载设备/算法 DLL，Runtime 不依赖 .NET |
| Contract conformance | 单位、坐标、时间、来源、错误、取消语义可执行验证 |
| Deterministic Replay | 结构严格等价；数值结果按版本化ComparisonProfile验证并保留可追溯记录 |
| Preview isolation | Preview慢/停/断开不增加Production Pool等待，队列与租约有界 |
| Cross-process lease safety | 隔离消费者崩溃可安全回收；挂起但存活时不凭心跳超时复用内存 |
| Actuation isolation | RunRecord/Recording/Artifact延迟或失败不进入默认控制结果Deadline路径 |
| External effect recovery | 确认丢失不被猜测或盲目重发；Actuation后Required Evidence失败产生正式可审计事件 |
| Persistence recovery | incomplete Run与Artifact临时写入可恢复，不产生虚假成功引用 |

测试失败时不能通过修改测试期望来迁就实现，除非对应契约变更已先获批准。

---

## 15. 边界变更流程

以下变化必须创建 ADR/RFC：

- 新增跨模块依赖；
- 公共 API/ABI/Schema 变化；
- 模块拆分或合并；
- 数据复制、线程或进程边界变化；
- 把原有可替换实现提升为长期契约；
- 例外允许某模块访问原本禁止的依赖。

ADR 至少记录问题、候选方案、选择、代价、兼容影响、迁移和撤销条件。临时例外必须有删除 Gate，不允许成为永久隐含架构。

---

## 16. 开工判定

模块可以进入实现，必须同时满足：

1. 所依赖契约已有明确版本快照；
2. `MODULE.md` 完整且无未知公共边界；
3. 工作项声明唯一 Builder 和非重叠写集；
4. 验收测试可以先写出名称、输入和期望；
5. 构建/测试命令与目标平台明确；
6. Reviewer 能在不询问 Builder 私有意图的情况下判定 PASS/BLOCK。

不满足这些条件时可以做调研或 Spike，但不得把 Spike 直接当作生产实现合并。

---

## 17. 文档绘图约定

架构文档中的图只作导航用途，规范性结论以对应条款和表格为准。为避免读者靠猜测判断箭头含义，本仓库架构文档遵循以下约定。

**强制规则：新增或实质重绘的依赖图、数据流图与禁止关系图，若箭头语义不能由标准图类型和边标签唯一确定，必须在图内或紧邻图前声明。** 这类图不得共用未声明的箭头，也不得在同一张图里混用两种未加标注的语义。标准 UML 2.0 时序图的消息语义与状态机的迁移语义已由图类型本身确定，无需重复说明；编码遵守[UML 2.0 图示规范](./QiVision_UML2_图示规范_v1.0.md)。

**本规则不追溯。** 既有的无歧义图不因未附声明而判为缺陷；它们在后续实质修改时再逐步统一。

**长期统一目标**（新增与重绘的图应采用）：

| 记法 | 含义 |
|---|---|
| `A --> B` | A 依赖 B |
| `A -->` 并标注「发布 / 发送」等动词 | 运行期数据流，箭头方向即数据流向 |
| `A -. 不得依赖 .-> B` | 禁止 A 依赖 B |

**当前例外，必须按图内声明阅读**：§10 的权威 DAG 采用相反方向（由被依赖方指向依赖方），§7.1 与 §9.1 为与之保持一致也采用该方向；§10 末尾禁止依赖文本块及其导航图 §10.1 则采用「不得依赖方 → 被依赖方」。**本次不翻转既有权威 DAG**，以免把绘图约定的变更扩大为依赖结论的变更；统一方向应作为独立工作项处理，并在同一次变更中同时更新 DAG、引用它的导航图与相关阅读说明。

另外三条既有约束在此一并登记，便于绘图时对照：**同一条规则只保留一张权威图**，其他位置以链接引用；**不使用聚合节点概括依赖集合不同的模块**，例如不得用一个「Runtime Core」节点同时表示 `R-BASE`、`R-BUFFER`、`R-WORKFLOW` 与 `R-PROTOCOL` 的依赖关系；**候选项在图中必须带候选标记**，不得画成已批准事实。

---

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 Gate A契约批准同步 | C-WORKFLOW、C-PROJECT、C-PROTOCOL的Gate A最小范围已分别由Decision Record批准；不改变依赖方向，也不外推为完整v1.0或Plugin ABI批准 |
| v0.1 Gate A契约候选状态同步 | 将C-WORKFLOW、C-PROJECT、C-PROTOCOL从最小预候选更新为带机器Schema与Conformance向量的Gate A候选；不改变模块依赖方向或批准状态 |
| v0.1 DM-L一致性修订 | 收紧R-WORKFLOW观察发布边界：调度线程发布有界非阻塞，不内联订阅者工作或执行复制/LOD/压缩/IPC/磁盘I/O |
| v0.1 | 建立面向长期平台和多 Agent 开发的模块目录、模块判据、允许依赖方向、写入所有权、架构适应性检查与开工判定 |
| v0.1 3D 修订 | 将 Viewer3D 拆为 WPF Host、原生 Core 与 Transport，明确重型点云不进入托管逐点渲染或 Runtime Core，并补充依赖方向 |
| v0.1 Preview 边界修订 | 新增 R-PREVIEW 可选应用服务；明确 LOD/字段裁剪/压缩不得进入 Workflow Engine 或 Protocol Server，也不得反压权威生产链路 |
| v0.1 数据管理与归类修订 | V3D-CORE/V3D-TRANSPORT移出Studio章节；新增D-ARTIFACT/D-RUNSTORE/D-RECORDING/D-CATALOG/D-RETENTION，禁止全局DataManager并冻结三类资源隔离与持久化依赖方向 |
| v0.1 契约预候选索引修订 | C-PROTOCOL、C-WORKFLOW、C-PROJECT链接到各自最小预候选并明确未批准状态，不改变模块依赖方向 |
| v0.1 Bootstrap目录一致性修订 | Operator产品域统一为`operator/{gateway,web}`，分别承载安全会话边界与Web HMI；消除与总体架构`operator-web/`命名冲突 |
| v0.1 文档绘图约定修订 | 新增不改变产品语义的绘图约定；要求有歧义的新图显式声明箭头语义，登记§10权威DAG方向为待独立统一的当前例外，不追溯否定既有无歧义图 |
