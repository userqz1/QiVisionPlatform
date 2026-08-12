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
| **[Data Contract Specification v1.0](./QiVision_Data_Contract_Specification_v1.0.md)** | **已发布长期规格**。DC-1～DC-14已由[DR-DC-S-001](./decisions/DR-DC-S-001.md)与[DR-DC-T-001](./decisions/DR-DC-T-001.md)逐项批准 |
| [Workflow Contract Gate A候选](./QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md) | C-WORKFLOW A-102候选；Schema/Registry/状态竞争表和14项向量已建立，未批准 |
| [Project / Recipe Contract Gate A候选](./QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md) | C-PROJECT A-103候选；Schema/迁移报告/样本和12项向量已建立，未批准 |
| [Platform Protocol Gate A候选](./QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md) | C-PROTOCOL A-104候选；逻辑Schema/命名空间和16项向量已建立，未批准且未选Transport/Codec |
| **[数据模型与数据管理架构 v0.1](./QiVision_数据模型与数据管理架构_v0.1.md)** | **D12部分批准**。DM-L七项由[DR-DM-L-001](./decisions/DR-DM-L-001.md)冻结；DM-E/DM-S九项待批准，GC算法OD-1开放 |
| [WPF Studio 与 C++ Runtime 技术方案](./QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md) | Studio 模块划分、MVVM 规则、通信协议、Viewer 分阶段、组件选型与许可证清单、原型验收 |
| **[3D Viewer 架构与验证方案](./QiVision_3D_Viewer架构与验证方案_v0.1.md)** | **D8-A责任边界已批准，D8-B待实测**：WPF Host、Native Core、Transport、本机/远程路径、静态/动态点云与宿主对照测试 |
| [第三方插件体系设计](./QiVision第三方插件体系设计_v0.1.md) | 五类插件、信任分级、隔离模型、插件 ABI、版本兼容、认证测试、开放阶段 |
| **[硬件集成层架构](./QiVision_硬件集成层架构_v0.1.md)** | **设备长期生命周期候选**：R-DEVICE、Capability组合、Session/重连代次、配置、采集、触发、工业I/O、诊断与跨平台部署 |
| [Device & Industrial I/O Plugin Profile最小候选](./QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md) | C-PLUGIN下的硬件Profile评审靶子；HW条款、20项Conformance和6项开放项，未批准且不定义ABI |
| **[模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md)** | 长期工程模块、允许/禁止依赖、Agent 写入所有权与架构适应性检查 |
| **[AI 协作开发与审查规范](./QiVision_AI协作开发与审查规范_v0.1.md)** | Orchestrator/Builder/Reviewer、Duo Agent、Evidence Pack、Sol High/XHigh 审查门与 Review Eval |
| **[Gate A 实施准备与任务依赖](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md)** | **准备计划，尚未开工**；入口/退出、任务 DAG、写集与证据制品 |
| [MODULE 模板](./templates/QiVision_MODULE_TEMPLATE.md) · [WORK ITEM 模板](./templates/QiVision_WORK_ITEM_TEMPLATE.md) · [REVIEW REPORT 模板](./templates/QiVision_REVIEW_REPORT_TEMPLATE.md) · [DECISION RECORD 模板](./templates/QiVision_DECISION_RECORD_TEMPLATE.md) | 模块、任务、独立审查和人类契约批准的标准格式 |
| [商业平台跨平台策略调研](./商业工业视觉平台_跨平台策略调研_v0.1.md) | HALCON、MERLIC、Aurora、Cognex、NI、KEYENCE、Basler（资料截至 2026-08，立项前需复核） |

```text
总体架构设计 v0.4（唯一主干）
├── Data Contract Specification（五项长期契约之一）
│   └── 数据模型与数据管理架构（D12 · 生命周期与持久化）
├── Workflow Contract Gate A候选（A-102 · 未批准）
├── Project / Recipe Contract Gate A候选（A-103 · 未批准）
├── Platform Protocol Gate A候选（A-104 · 未批准）
├── WPF Studio + C++ Runtime 技术方案
│   └── 3D Viewer 架构与验证方案（D8）
├── 第三方插件体系设计
│   └── 硬件集成层架构
│       └── Device & Industrial I/O Plugin Profile最小候选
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

**尚未进入平台代码实现。** 当前已经具备总体架构、已批准Data Contract v1.0、部分批准的数据管理边界，以及Workflow/Project/Protocol三份带机器Schema与向量的Gate A候选；这些仍是开工准备，不代表剩余DM/契约已批准或A-2xx可以启动。

## 当前最高优先级

**D7 — Data Contract**：[Data Contract Specification v1.0](./QiVision_Data_Contract_Specification_v1.0.md)的 **DC-1～DC-14全部批准**。DC-S负责单位、坐标、无效值、深度、精度与旋转；DC-T负责时间、来源与等价。Data Contract单项入口已满足，但消费者生产实现仍等待DM、三份Gate A契约范围及环境/数据等其余入口。

**D12 — 数据模型与管理**：DM-L（DM-1～DM-5、DM-14、DM-16）已由[DR-DM-L-001](./decisions/DR-DM-L-001.md)批准，冻结发布/放弃生命周期、身份分离、热路径、Lease/Pool/Preview安全和DataPublicationPort责任边界；DM-E与DM-S九项仍待评审。因此完整DM入口和A-2xx生产实现仍被阻塞。具体GC算法继续作为OD-1留到生产Retention实现前单独批准。

**评审方式**：DC-S、DC-T和DM-L已经逐批批准；下一步依次评审DM-E（DM-6、DM-9、DM-10、DM-15）与DM-S（DM-7～DM-8、DM-11～DM-13），每批继续形成带批准人、UTC时间和源文档哈希的Decision Record。D8-A已由[DR-D8-A-001](./decisions/DR-D8-A-001.md)批准，其他产品决策按各自Gate处理。

**三份Gate A候选**：C-WORKFLOW、C-PROJECT、C-PROTOCOL已经补齐机器可读Schema/Registry、样本和语言无关Conformance向量；当前仍是未批准候选，必须在DM-E/DM-S冻结后完成差异复核、独立Sol XHigh审查及Human Contract Owner的范围Decision Record，才能关闭A-2xx契约入口。有限范围批准不等于完整契约v1.0发布，也不选择Transport、数据库或Plugin ABI。

**一次性收口入口**：[Gate A审批包](../gates/preparation/GATE_A_APPROVAL_PACKAGE.md)把DM-E、DM-S与三份Gate A契约整理为一次人类指令、五份独立Decision Record；[入口状态表](../gates/preparation/GATE_A_ENTRY_STATUS.md)区分契约批准与Linux环境、数据、目标硬件、3D准备和Review Eval等真实工程证据。

其余待决：**D8-A Viewer责任边界已批准**（WPF Host + Native Core + 独立Transport；不批准GPU后端、Transport机制或部署形态）；**D8-B 宿主形态仍待实测**（阶段A必须比较 `HwndHost`、`D3DImage`/合成，或对缺失路径形成经人类批准的Waiver；独立进程按隔离收益决定）。另有 D9节点画布组件、D4认证伙伴Plugin SDK开放范围、D6首个参考工业通信适配器、D10 .NET发布形态、D11平台性能预算（阶段A测量、阶段B前冻结）。

## 相关代码库

- 外部QiVision算法库：不并入本平台仓库；实际本地/CI路径由环境或依赖清单登记。平台只通过Runtime Algorithm Adapter与其稳定C ABI接入，不直接依赖算法内部C++类型。
