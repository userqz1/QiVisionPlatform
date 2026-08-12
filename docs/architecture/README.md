# QiVision 软件平台设计资料

本目录用于沉淀 QiVision 通用工业视觉软件平台的产品架构、技术决策、长期契约和 AI 协作实施准备。

## 当前决策

```text
Studio       C# + .NET + WPF，仅正式支持 Windows
Runtime      C++，支持 Windows / Linux，后续扩展 Linux ARM64
Algorithms   现有 C++ 算法库 + 稳定 C ABI
Operator     Web HMI 优先
Platform SDK C++ / .NET 在生产集成阶段正式交付；C / Python 按集成需求提供
Algorithm SDK 现有 C ABI继续保留，并与Platform SDK严格区分
诊断         qivision-devicectl 跨平台 CLI，Linux 现场无需安装 Studio
```

关键原则：WPF 只属于 Studio 表现层，不进入 Runtime、算法库、设备插件、项目格式和平台协议。

目标客户：自动化设备厂/OEM、视觉系统集成商/SI，以及制造企业内部视觉与自动化团队。QiVision是横向平台，不内置单一客户的检测工艺；客户差异通过Project、Recipe、插件、模板与上层应用实现。

## 文档

| 文档 | 角色 |
|---|---|
| **[总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md)** | **唯一架构主干**，含决策登记表与验收原则 |
| **[Data Contract Specification v0.1 修订稿](./QiVision_Data_Contract_Specification_v0.1.md)** | **长期规格草案**。已完成语义一致性修订，DC-1 ~ DC-14 仍待评审批准 |
| [Workflow Contract 最小预候选](./QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md) | C-WORKFLOW评审靶子；稳定WF条款、依赖/开放项、Conformance场景与A-102提升条件，未批准 |
| [Project / Recipe Contract 最小预候选](./QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md) | C-PROJECT评审靶子；身份/Revision、资源、迁移、策略和A-103提升条件，未批准 |
| [Platform Protocol 最小预候选](./QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md) | C-PROTOCOL评审靶子；服务面、会话、能力、错误、命令/事件和A-104提升条件，未批准且未选传输技术 |
| **[数据模型与数据管理架构 v0.1](./QiVision_数据模型与数据管理架构_v0.1.md)** | **D12 候选**。DataObject生命周期、三种引用、资源池隔离、Artifact/RunRecord/Recording/Catalog/Retention/Replay，DM-1 ~ DM-16待批准，GC算法OD-1开放 |
| [WPF Studio 与 C++ Runtime 技术方案](./QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md) | Studio 模块划分、MVVM 规则、通信协议、Viewer 分阶段、组件选型与许可证清单、原型验收 |
| **[3D Viewer 架构与验证方案](./QiVision_3D_Viewer架构与验证方案_v0.1.md)** | **D8 待评审**：WPF Host、Native Core、Transport、本机/远程路径、静态/动态点云与宿主对照测试 |
| [第三方插件体系设计](./QiVision第三方插件体系设计_v0.1.md) | 五类插件、信任分级、隔离模型、插件 ABI、版本兼容、认证测试、开放阶段 |
| **[硬件集成层架构](./QiVision_硬件集成层架构_v0.1.md)** | **设备长期生命周期候选**：R-DEVICE、Capability组合、Session/重连代次、配置、采集、触发、工业I/O、诊断与跨平台部署 |
| [Device & Industrial I/O Plugin Profile最小候选](./QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md) | C-PLUGIN下的硬件Profile评审靶子；HW条款、20项Conformance和6项开放项，未批准且不定义ABI |
| [R-DEVICE Runtime Device Service模块候选](../modules/R-DEVICE/MODULE.md) | 把HD-1/HW-OD-01落成可评审MODULE：设备目录、Binding、Session、配置、健康/恢复、并发/Buffer、Conformance；Proposed且未批准 |
| **[模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md)** | 长期工程模块、允许/禁止依赖、Agent 写入所有权与架构适应性检查 |
| **[AI 协作开发与审查规范](./QiVision_AI协作开发与审查规范_v0.1.md)** | Orchestrator/Builder/Reviewer、Duo Agent、Evidence Pack、Sol High/XHigh 审查门与 Review Eval |
| **[Gate A 实施准备与任务依赖](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md)** | **准备计划，尚未开工**；入口/退出、任务 DAG、写集与证据制品 |
| [MODULE 模板](./templates/QiVision_MODULE_TEMPLATE.md) · [WORK ITEM 模板](./templates/QiVision_WORK_ITEM_TEMPLATE.md) · [REVIEW REPORT 模板](./templates/QiVision_REVIEW_REPORT_TEMPLATE.md) · [DECISION RECORD 模板](./templates/QiVision_DECISION_RECORD_TEMPLATE.md) | 模块、任务、独立审查和人类契约批准的标准格式 |
| [商业平台跨平台策略调研](./商业工业视觉平台_跨平台策略调研_v0.1.md) | HALCON、MERLIC、Aurora、Cognex、NI、KEYENCE、Basler（资料截至 2026-08，立项前需复核） |

```text
总体架构设计 v0.4（唯一主干）
├── Data Contract Specification（五项长期契约之一）
│   └── 数据模型与数据管理架构（D12 · 生命周期与持久化）
├── Workflow Contract 最小预候选（A-102 输入）
├── Project / Recipe Contract 最小预候选（A-103 输入）
├── Platform Protocol 最小预候选（A-104 输入）
├── WPF Studio + C++ Runtime 技术方案
│   └── 3D Viewer 架构与验证方案（D8）
├── 第三方插件体系设计
│   └── 硬件集成层架构
│       └── Device & Industrial I/O Plugin Profile最小候选
│           └── R-DEVICE Runtime Device Service模块候选（Proposed）
├── 模块边界与依赖规则
│   └── AI 协作开发与审查规范
│       ├── MODULE / WORK ITEM / REVIEW REPORT / DECISION RECORD 模板
│       └── Gate A 实施准备与任务依赖
└── 商业工业视觉平台跨平台策略调研
```

> 3D 传感器接入按 **Device Plugin** 处理，其内部实现（结构光解算、标定）属于插件与传感器产品线，不进入平台架构。平台只承诺 `DepthMap` / `PointCloud` 数据契约。

## 产品边界

```mermaid
flowchart LR
    S["QiVision Studio<br/>Windows · WPF"] -->|"项目、调试、部署"| R["QiVision Runtime<br/>Windows/Linux · C++"]
    H["QiVision Operator<br/>Web HMI"] -->|"生产操作"| R
    C["qivision-devicectl<br/>跨平台 CLI"] -->|"现场设备诊断"| R
    R --> A["QiVision算法库<br/>C++ · C ABI"]
    R --> D["设备与工业通信插件"]
```

## 当前实施状态

**尚未进入平台代码实现。** 当前已经具备总体架构、Data决策草案、Workflow/Project/Protocol最小预候选、硬件集成层与Device/I/O Profile候选、模块边界、AI 协作门禁、模板和 Gate A 任务依赖；这些是开工准备，不代表 Gate A 已启动、长期契约已批准或任何模块已经完成。

## 当前最高优先级

**D7 — Data Contract**：修订草案已出（[Data Contract Specification v0.1](./QiVision_Data_Contract_Specification_v0.1.md)），形成 **DC-1 ~ DC-14 共 14 项可批准决策**。除单位、坐标、无效值、时间、来源、精度和显式深度映射外，DC-14进一步区分结构严格等价与按版本化ComparisonProfile判定的数值等价，禁止平台全局隐式浮点容差。下一动作是逐项评审和冻结 v1.0；它是 Gate A 消费者生产实现的入口条件，批准前只允许文档、仓库 Bootstrap 和不固化长期语义的隔离 Spike。

**D12 — 数据模型与管理**：候选规格已出，DM-1 ~ DM-16 尚待评审。它明确不建设全局万能 `DataManager`，并把 Production/Preview/Recording 资源隔离、跨进程Lease安全回收、Actuation磁盘隔离、`ExternalEffectRecord`与Actuation后Required Recording证据缺口、Artifact/RunRecord边界、DataPublicationPort、录制完整性、保留和Replay纳入Gate A入口；具体GC算法作为OD-1留到生产Retention实现前单独批准。

**评审方式**：不要一次评30项。Gate A准备文档将其拆为DC-S（DC-1~8、11~12）、DC-T（DC-9~10、13~14）、DM-L（DM-1~5、14、16）、DM-E（DM-6、9、10、15）和DM-S（DM-7~8、11~13）五批；每批逐项形成带人类批准人、UTC时间和源文档哈希的Decision Record。D8-A可独立先审，其他产品决策按各自Gate处理。

**三份最小预候选**：C-WORKFLOW、C-PROJECT、C-PROTOCOL现已有带稳定条款ID的评审靶子，避免A-102～A-104从空白页起草。它们只登记核心语义、上游依赖、开放项和Conformance入口；DC/DM批准后仍须由各A-1xx工作项补机器可读定义和测试向量，经过独立审查及Human Contract Owner对Gate A最小范围的Decision Record批准，才能关闭A-2xx生产实现入口。有限范围批准不等于完整契约v1.0发布。

其余待决：D8 已拆分为 **D8-A Viewer责任边界**（WPF Host + Native Core + Transport，可先评审且明确不包含D3D11等后端选型）与 **D8-B 宿主形态**（阶段A必须比较 `HwndHost`、`D3DImage`/合成，或对缺失路径形成经人类批准的Waiver；独立进程按隔离收益决定）；另有 D9节点画布组件、D4认证伙伴Plugin SDK开放范围、D6首个参考工业通信适配器、D10 .NET发布形态、D11平台性能预算（阶段A测量、阶段B前冻结）。

## 相关代码库

- 外部QiVision算法库：不并入本平台仓库；实际本地/CI路径由环境或依赖清单登记。平台只通过Runtime Algorithm Adapter与其稳定C ABI接入，不直接依赖算法内部C++类型。
