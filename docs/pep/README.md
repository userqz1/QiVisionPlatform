# docs/pep — QiVision PEP 母产品权威文档集

> **一句话**：QiVision PEP（Product Engineering Platform）是我们唯一的母产品——一个带图形界面（PEP Workbench）、以 QiVision Forge Engine 为生成核心的内部软件产品工程平台；它管理 Platform Releases、Capability Packages、Product Extensions、Templates、Product Definitions 五类资产，产出可安装的 Product Distributions；2D/相机/DNN/3D 是未来经 PEP 派生的子产品，不是第一阶段目标。

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED**；由 [DR-PEP-001](../../decisions/DR-PEP-001.md) 批准，规范性语义快照为 `9987503473553976175a058e436a2b2b71c9d1d0` |
| 基线 | `main@097c53b`；输入资料 `claude/docs-product-platform-001@fd9dbb6`（冻结，只读，不合并） |
| 权威地位 | 本目录为最高产品/架构文档层；Platform Core 及长期契约按各自领域继续权威 |
| 实现进度 | **PEP 第一阶段（PEP-0～PEP-5）已在本地完成**；PEP-5 按 [DR-PEP-010](../../decisions/DR-PEP-010.md) 以 Human-approved role waiver + Builder self-verification 收口：根解决方案 0 警告/0 错误、20 套程序 `228/228 PASS`、双根离线启动通过；实现树以 `main@91becb9e74bfdc132ea9e1b0f48acbf622a2bf17` 合并，未推送远程 |
| 试用就绪 | **PEP-6 已在本地完成 Builder 自验证并合并至 `main@396b3ac`**：运维查询、存储健康、零 PEP 依赖 Product Lifecycle Kit、不可变安装、显式激活/回滚和双版本离线纵向验收均已闭环；根解决方案 0 警告/0 错误，22 套程序 `253/253 PASS`。证据按 [DR-PEP-012](../../decisions/DR-PEP-012.md) 记录为 Human-approved role waiver + Builder self-verification，不是独立 Reviewer PASS，未推送远程 |
| 当前产品焦点 | [PEP 产品完成度与用户旅程](./QiVision_PEP_产品完成度与用户旅程_v0.1.md)：内部试用交付拆为 PEP Authoring 与 Product Lifecycle Kit，由精确 commit/tree、逐文件哈希与 package-only 旅程收口；Camera Viewer 产品代码暂停。CV-A1a 契约保留，CV-A1b、CV-A2 与后续产品波次仍锁定 |
| 生产候选 | **PEP-7 外部 Pro 的 8 项 P1 已实施收口**：[DR-PEP-013](../../decisions/DR-PEP-013.md) 范围与 [DR-PEP-014](../../decisions/DR-PEP-014.md) 角色 Waiver 不变；安装后的正式 Host、accepted 构建冻结、工具链预授权、单事务回滚、版本一致、Ready 协议、封闭证据与私钥零残留均纳入机器门。每个精确提交的通过状态只由正式 Evidence Archive 决定；证据不是独立 Reviewer PASS，商业证书链与独立 clean VM 仍未验证 |
| 下一大阶段 | [PEP-8 组件驱动产品组装](./QiVision_PEP_组件驱动产品组装架构_v0.1.md) 已由 [DR-PEP-015](../../decisions/DR-PEP-015.md) 批准。PEP8-A 已独立有限复审 PASS 并合并到本地 `main@2496ee4`；[PEP8-B/C 开工收口](../work-items/WI-PEP8-BC-START-CLOSURE-001.md) 与 DR-PEP-016 仍为未批准候选，B～G 未解锁，生产代码与第三方包均未开始 |

## 阅读顺序

| # | 文档 | 回答的问题 |
|---|---|---|
| 1 | [QiVision_PEP_UML2_4加1架构视图_v1.0.md](./QiVision_PEP_UML2_4加1架构视图_v1.0.md) | 用例驱动的统一入口：角色目标、核心对象、模块、内部通信、部署，以及用例→API→Owner→验证追踪 |
| 2 | [QiVision_PEP_总体架构_v1.0.md](./QiVision_PEP_总体架构_v1.0.md) | PEP 是什么、为什么是母产品、十条唯一产品关系、部署边界、三阶段范围、OD-PEP-01~06 第一阶段批准取值 |
| 3 | [QiVision_PEP_资产模型与产品派生_v0.1.md](./QiVision_PEP_资产模型与产品派生_v0.1.md) | 十对象权威表、对象不变量、六条边界澄清、产品演进与派生数据流、契约不动声明 |
| 4 | [QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md](./QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md) | 多 Agent 必须共享的身份投影、JCS、Variant/Distribution/Record 哈希与 Golden |
| 5 | [QiVision_Forge_引擎模块与接口_v0.1.md](./QiVision_Forge_引擎模块与接口_v0.1.md) | 11 个 F-\* 逻辑模块、直接依赖矩阵、Ports、Operation Coordinator、恢复/发布并发与实现波次 |
| 6 | [QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md](./QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md) | Forge Application 命令/查询、过程状态、事件、错误、Port 操作、崩溃恢复与 PEP-0 实现门槛 |
| 7 | [QiVision_PEP_产品功能与Workbench设计_v0.1.md](./QiVision_PEP_产品功能与Workbench设计_v0.1.md) | 六角色、产品信息架构、第一版四工作面、UI-CLI-SDK 单一模型规则 |
| 8 | [examples/](./examples/README.md) | Mock Camera Viewer 输入/Plan/Manifest、真实摘要 Golden 与四种 Build Record 终态 |
| 9 | [迁移执行方案](../architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md) | 已批准候选如何转为当前权威文档层 |
| 10 | [WI-PEP-MOTHER-PRODUCT-V1-001](../work-items/WI-PEP-MOTHER-PRODUCT-V1-001.md) | 本候选集的工作卡（写集/验收/停止条件） |
| 11 | [成熟开发平台机制对照与收敛](./QiVision_PEP_成熟开发平台机制对照与收敛_v0.1.md) | Qt Creator/Eclipse/VS Code DAP/Kubernetes/Backstage 的官方机制如何转为 QiVision 自己的对象与边界 |
| 12 | [Product Launch、Development Run 与本地监督协议候选](./QiVision_Product_Run_Profile与本地监督协议_v0.1.md) | 交付入口、Kit、开发配置、Run Plan、Run Session、生命周期监督和未来调试边界 |
| 13 | [Camera Viewer MVP 产品与架构候选](../products/camera-viewer/QiVision_Camera_Viewer_MVP_产品与架构候选_v0.1.md) | 首个真实子产品的目标、进程/模块、内部通信、PEP 资产映射和实施波次 |
| 14 | [PEP 产品完成度与用户旅程](./QiVision_PEP_产品完成度与用户旅程_v0.1.md) | 当前哪些功能真实可用、哪些仍是 Mock、哪些缺失，以及一键验收/打包入口 |
| 15 | [PEP-7 生产候选开工收口](../work-items/WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001.md) | 从内部 Pilot 到生产工程候选所需的签名信任、真实构建、安装交付、UML 视图、波次和停止条件 |
| 16 | [PEP7-A 信任与构建来源公共契约](../work-items/WI-PEP7-A-TRUST-BUILD-CONTRACT-001.md) | 五类机器契约与 Golden、Signer/Verifier 权限边界，以及 B2 受控构建端口迁移方案 |
| 17 | [PEP7-B1 目标机本地信任](../work-items/WI-PEP7-B1-TRUST-VERIFIER-001.md) | acceptance 签名封套、阈值/轮换/撤销/过期与 Lifecycle fail-closed 接线 |
| 18 | [PEP7-B2 受控真实构建](../work-items/WI-PEP7-B2-CONTROLLED-BUILD-001.md) | 不可变输入/Profile、v2 请求、固定 Adapter、真实 Reference Product 与 build provenance |
| 19 | [PEP7-C1 Windows 自包含双包](../work-items/WI-PEP7-C1-WINDOWS-DELIVERY-001.md) | runtime pack 来源闭包、双 MSI、acceptance Authenticode、安装/修复/升级/回滚/卸载与离线入口 |
| 20 | [PEP7-D 生产候选纵向验收](../work-items/WI-PEP7-D-PRODUCTION-CANDIDATE-001.md) | 精确源码、受控构建、目标机信任、显式发布、双包生命周期、离线子产品与 Evidence Pack |
| 21 | [PEP7 外部 Pro 审查缺口收口](../work-items/WI-PEP7-PRO-REVIEW-CLOSURE-001.md) | 8 项 P1 的精确修复、package-only 正式链、封闭证据验证和剩余 NOT_VERIFIED |
| 22 | [PEP 组件驱动产品组装架构](./QiVision_PEP_组件驱动产品组装架构_v0.1.md) | PEP Product Component、子产品 Runtime Node、参数自动控件、Product UI Composition、第三方采用边界和 PEP8-S～G 波次；DR-PEP-015 已批准并只解锁 S/A |
| 23 | [PEP-8 组件驱动产品组装开工收口](../work-items/WI-PEP8-START-CLOSURE-001.md) | 组件机器契约、依赖 Spike、Workbench 产品组装、本地运行、独立 Reference Product 与快速审查门；DR-PEP-015 已批准并只解锁 PEP8-S/A |
| 24 | [PEP8-B/C 开工收口候选](../work-items/WI-PEP8-BC-START-CLOSURE-001.md) | Catalog Snapshot v2、唯一 Product Assembly Application API、Component Catalog/Validator/Resolver 与 API-only Workbench Composer 的模块、顺序、写集和验收；当前未批准 |

## 命名纪律（速查）

规范术语：**QiVision PEP**（母产品）/ **PEP Workbench**（图形界面）/ **QiVision Forge Engine**（生成核心，中文别名"产品工厂"）/ **Platform Core**（平台底座）/ **Capability Package**（共享能力包）/ **Product Extension**（产品专属扩展，**不缩写为 PEP**）/ **Product Definition** / **Product Distribution**。

三条反命名规则：不把 Platform Core 称作母产品；不把 Forge Engine 当独立母产品或部署到客户现场；PEP 不是无界面的 CI 脚本集合。

## Mock 示例的性质

`examples/` 全部内容为**非正式 Schema、非商业子产品、Mock 测试夹具**：`mock.camera-viewer` 只用于验证第一阶段纵向闭环（Workbench→Definition→Forge→Plan→Mock 构建/测试→Distribution→Manifest/Record），不属于任何正式产品线。
