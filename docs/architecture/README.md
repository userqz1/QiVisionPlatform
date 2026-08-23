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
| **[QiVision PEP 总体架构 v1.0](../pep/QiVision_PEP_总体架构_v1.0.md)** | **最高产品/架构主干**：母产品、Workbench、Forge、Platform Core、产品派生与第一阶段边界 |
| **[Platform Core 总体架构 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md)** | 共享运行底座权威，含决策登记表与验收原则 |
| **[Data Contract Specification v1.0](./QiVision_Data_Contract_Specification_v1.0.md)** | **已发布长期规格**。DC-1～DC-14已由[DR-DC-S-001](./decisions/DR-DC-S-001.md)与[DR-DC-T-001](./decisions/DR-DC-T-001.md)逐项批准 |
| [Workflow Contract Gate A快照](./QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md) | C-WORKFLOW A-102最小范围由[DR-WORKFLOW-GATEA-001](./decisions/DR-WORKFLOW-GATEA-001.md)批准；不是完整v1.0 |
| [Project / Recipe Contract Gate A快照](./QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md) | C-PROJECT A-103最小范围由[DR-PROJECT-GATEA-001](./decisions/DR-PROJECT-GATEA-001.md)批准；不是完整v1.0 |
| [Platform Protocol Gate A快照](./QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md) | C-PROTOCOL A-104最小范围由[DR-PROTOCOL-GATEA-001](./decisions/DR-PROTOCOL-GATEA-001.md)批准；未选Transport/Codec且不是完整v1.0 |
| [Plugin Contract最小候选](./QiVision_Plugin_Contract_Minimal_Candidate_v0.1.md) | C-PLUGIN评审靶子；已进入统一基线但仍未批准，不构成Plugin ABI/SDK承诺 |
| **[数据模型与数据管理架构 v0.1](./QiVision_数据模型与数据管理架构_v0.1.md)** | **DM-1～DM-16全部批准**：DR-DM-L-001、DR-DM-E-001、DR-DM-S-001；GC算法OD-1开放 |
| [历史产品平台与产品派生架构 v0.1](./QiVision_产品平台与产品派生架构_v0.1.md) | **SUPERSEDED**；已被 `docs/pep/` 吸收，仅作历史输入 |
| [WPF Studio 与 C++ Runtime 技术方案](./QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md) | Studio 模块划分、MVVM 规则、通信协议、Viewer 分阶段、组件选型与许可证清单、原型验收 |
| **[3D Viewer 架构与验证方案](./QiVision_3D_Viewer架构与验证方案_v0.1.md)** | **D8-A责任边界已批准，D8-B待实测**：WPF Host、Native Core、Transport、本机/远程路径、静态/动态点云与宿主对照测试 |
| [第三方插件体系设计](./QiVision第三方插件体系设计_v0.1.md) | 五类插件、信任分级、隔离模型、插件 ABI、版本兼容、认证测试、开放阶段 |
| **[硬件集成层架构](./QiVision_硬件集成层架构_v0.1.md)** | **设备长期生命周期候选**：R-DEVICE、Capability组合、Session/重连代次、配置、采集、触发、工业I/O、诊断与跨平台部署 |
| [Device & Industrial I/O Plugin Profile最小候选](./QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md) | C-PLUGIN下的硬件Profile评审靶子；HW条款、20项Conformance和6项开放项，未批准且不定义ABI |
| **[模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md)** | 长期工程模块、允许/禁止依赖、Agent 写入所有权与架构适应性检查 |
| **[平台实现架构与接口总览](./QiVision_平台实现架构与接口总览_v0.1.md)** | 将总体架构映射为六层模块、内部端口、跨进程接口、运行链路与当前设计缺口 |
| **[UML 2.0 图示规范](./QiVision_UML2_图示规范_v1.0.md)** | 架构、部署、活动、状态、时序与对象图的 PlantUML 编码及语义边界；图只重述权威条款 |
| **[Runtime模块索引](../modules/README.md)** | R-BASE、R-BUFFER、R-DEVICE、R-WORKFLOW的状态、依赖和实现入口 |
| **[AI 协作开发与审查规范](./QiVision_AI协作开发与审查规范_v0.1.md)** | Orchestrator/Builder/Reviewer、Duo Agent、Evidence Pack、Sol High/XHigh 审查门与 Review Eval |
| **[Gate A 实施准备与任务依赖](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md)** | 已允许按工作项准入生产实现；维护入口/退出、任务DAG与直接依赖，G-03在Gate A退出前关闭 |
| [MODULE 模板](./templates/QiVision_MODULE_TEMPLATE.md) · [WORK ITEM 模板](./templates/QiVision_WORK_ITEM_TEMPLATE.md) · [REVIEW REPORT 模板](./templates/QiVision_REVIEW_REPORT_TEMPLATE.md) · [DECISION RECORD 模板](./templates/QiVision_DECISION_RECORD_TEMPLATE.md) | 模块、任务、独立审查和人类契约批准的标准格式 |
| [商业平台跨平台策略调研](./商业工业视觉平台_跨平台策略调研_v0.1.md) | HALCON、MERLIC、Aurora、Cognex、NI、KEYENCE、Basler（资料截至 2026-08，立项前需复核） |

```text
总体架构设计 v0.4（唯一主干）
├── Data Contract Specification（五项长期契约之一）
│   └── 数据模型与数据管理架构（D12 · 生命周期与持久化）
├── Workflow Contract Gate A快照（A-102 · 限范围批准）
├── Project / Recipe Contract Gate A快照（A-103 · 限范围批准）
├── Platform Protocol Gate A快照（A-104 · 限范围批准）
├── Plugin Contract最小候选（待批准，不冻结ABI）
├── 产品平台与产品派生架构（内部产品工厂候选）
├── WPF Studio + C++ Runtime 技术方案
│   └── 3D Viewer 架构与验证方案（D8）
├── 第三方插件体系设计
│   └── 硬件集成层架构
│       └── Device & Industrial I/O Plugin Profile最小候选
├── 模块边界与依赖规则
│   ├── 平台实现架构与接口总览
│   └── Runtime模块索引
│   └── AI 协作开发与审查规范
│       ├── MODULE / WORK ITEM / REVIEW REPORT / DECISION RECORD 模板
│       └── Gate A 实施准备与任务依赖
└── 商业工业视觉平台跨平台策略调研
```

> 3D 传感器接入按 **Device Plugin** 处理，其内部实现（结构光解算、标定）属于插件与传感器产品线，不进入平台架构。平台只承诺 `DepthMap` / `PointCloud` 数据契约。

## 产品边界

```plantuml
@startuml
' UML 2.0 component diagram
title 产品边界
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "QiVision Studio\nWindows · WPF" as S
component "QiVision Runtime\nWindows/Linux · C++" as R
S --> R : 项目、调试、部署
component "QiVision Operator\nWeb HMI" as H
H --> R : 生产操作
component "qivision-devicectl\n跨平台 CLI" as C
C --> R : 现场设备诊断
component "QiVision算法库\nC++ · C ABI" as A
R --> A
component "设备与工业通信插件" as D
R --> D
@enduml
```

## 当前实施状态

**平台已允许按工作项进入生产代码实现。** Data Contract v1.0、DM-1～DM-16及Workflow/Project/Protocol三份Gate A最小范围已经批准，契约入口#1～#3已关闭；每个A-2xx仍须分别满足其MODULE/Work Item、直接依赖、目标环境、数据与测试门。Review Eval G-03与实现并行推进，并在Gate A退出前关闭，不再单独阻塞A-2xx开工。

## 当前最高优先级

**D7 — Data Contract**：[Data Contract Specification v1.0](./QiVision_Data_Contract_Specification_v1.0.md)的 **DC-1～DC-14全部批准**。DC-S负责单位、坐标、无效值、深度、精度与旋转；DC-T负责时间、来源与等价。连同已批准DM与三份Gate A契约范围，契约入口#1～#3已经满足；消费者生产实现仍等待环境、数据、硬件和任务等其余入口。

**D12 — 数据模型与管理**：DM-L由[DR-DM-L-001](./decisions/DR-DM-L-001.md)、DM-E由[DR-DM-E-001](./decisions/DR-DM-E-001.md)、DM-S由[DR-DM-S-001](./decisions/DR-DM-S-001.md)批准，DM-1～DM-16的Gate A入口已满足。具体GC算法继续作为OD-1留到生产Retention实现前单独批准，生产Artifact自动物理删除仍被禁止。

**评审状态**：DC-S、DC-T、DM-L、DM-E和DM-S已经逐批批准；D8-A已由[DR-D8-A-001](./decisions/DR-D8-A-001.md)批准。D8-B、OD-1及其他实现型产品决策继续按各自Gate处理。

**三份Gate A快照**：C-WORKFLOW、C-PROJECT、C-PROTOCOL已经补齐机器可读Schema/Registry、样本和语言无关Conformance向量，并分别由三份Decision Record限范围批准。契约入口已关闭，但有限批准不等于完整契约v1.0发布，也不选择Transport、数据库或Plugin ABI，更不单独授权A-2xx。

**一次性收口已完成**：[Gate A审批包](../gates/preparation/GATE_A_APPROVAL_PACKAGE.md)记录一次人类指令与五份独立Decision Record；[入口状态表](../gates/preparation/GATE_A_ENTRY_STATUS.md)继续区分已关闭的契约入口与Linux环境、数据、目标硬件、3D准备和Review Eval等真实工程证据。

其余待决：**D8-A Viewer责任边界已批准**（WPF Host + Native Core + 独立Transport；不批准GPU后端、Transport机制或部署形态）；**D8-B 宿主形态仍待实测**（阶段A必须比较 `HwndHost`、`D3DImage`/合成，或对缺失路径形成经人类批准的Waiver；独立进程按隔离收益决定）。另有 D9节点画布组件、D4认证伙伴Plugin SDK开放范围、D6首个参考工业通信适配器、D10 .NET发布形态、D11平台性能预算（阶段A测量、阶段B前冻结）。

## 相关代码库

- 外部QiVision算法库：不并入本平台仓库；实际本地/CI路径由环境或依赖清单登记。平台只通过Runtime Algorithm Adapter与其稳定C ABI接入，不直接依赖算法内部C++类型。
