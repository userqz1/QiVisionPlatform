# docs/pep — QiVision PEP 母产品权威文档集

> **一句话**：QiVision PEP（Product Engineering Platform）是我们唯一的母产品——一个带图形界面（PEP Workbench）、以 QiVision Forge Engine 为生成核心的内部软件产品工程平台；它管理 Platform Releases、Capability Packages、Product Extensions、Templates、Product Definitions 五类资产，产出可安装的 Product Distributions；2D/相机/DNN/3D 是未来经 PEP 派生的子产品，不是第一阶段目标。

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED**；由 [DR-PEP-001](../../decisions/DR-PEP-001.md) 批准，规范性语义快照为 `9987503473553976175a058e436a2b2b71c9d1d0` |
| 基线 | `main@097c53b`；输入资料 `claude/docs-product-platform-001@fd9dbb6`（冻结，只读，不合并） |
| 权威地位 | 本目录为最高产品/架构文档层；Platform Core 及长期契约按各自领域继续权威 |
| 实现进度 | PEP-0～PEP-2 完成；[PEP-3 开工边界](../work-items/WI-PEP3-START-CLOSURE-001.md)已由 [DR-PEP-005](../../decisions/DR-PEP-005.md) 批准；[PEP3-A](../work-items/WI-PEP3-CONTRACT-001.md)、[PEP3-B](../work-items/WI-PEP3-INFRASTRUCTURE-001.md) 与 [PEP3-C2 F-CONFORMANCE](../work-items/WI-PEP3-CONFORMANCE-001.md) 均已独立 Reviewer PASS 并合入本地 main；PEP-4/5 未授权 |

## 阅读顺序

| # | 文档 | 回答的问题 |
|---|---|---|
| 1 | [QiVision_PEP_总体架构_v1.0.md](./QiVision_PEP_总体架构_v1.0.md) | PEP 是什么、为什么是母产品、十条唯一产品关系、部署边界、三阶段范围、OD-PEP-01~06 第一阶段批准取值 |
| 2 | [QiVision_PEP_资产模型与产品派生_v0.1.md](./QiVision_PEP_资产模型与产品派生_v0.1.md) | 十对象权威表、对象不变量、六条边界澄清、产品演进与派生数据流、契约不动声明 |
| 3 | [QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md](./QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md) | 多 Agent 必须共享的身份投影、JCS、Variant/Distribution/Record 哈希与 Golden |
| 4 | [QiVision_Forge_引擎模块与接口_v0.1.md](./QiVision_Forge_引擎模块与接口_v0.1.md) | 11 个 F-\* 逻辑模块、直接依赖矩阵、Ports、Operation Coordinator、恢复/发布并发与实现波次 |
| 5 | [QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md](./QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md) | Forge Application 命令/查询、过程状态、事件、错误、Port 操作、崩溃恢复与 PEP-0 实现门槛 |
| 6 | [QiVision_PEP_产品功能与Workbench设计_v0.1.md](./QiVision_PEP_产品功能与Workbench设计_v0.1.md) | 六角色、产品信息架构、第一版四工作面、UI-CLI-SDK 单一模型规则 |
| 7 | [examples/](./examples/README.md) | Mock Camera Viewer 输入/Plan/Manifest、真实摘要 Golden 与四种 Build Record 终态 |
| 8 | [迁移执行方案](../architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md) | 已批准候选如何转为当前权威文档层 |
| 9 | [WI-PEP-MOTHER-PRODUCT-V1-001](../work-items/WI-PEP-MOTHER-PRODUCT-V1-001.md) | 本候选集的工作卡（写集/验收/停止条件） |

## 命名纪律（速查）

规范术语：**QiVision PEP**（母产品）/ **PEP Workbench**（图形界面）/ **QiVision Forge Engine**（生成核心，中文别名"产品工厂"）/ **Platform Core**（平台底座）/ **Capability Package**（共享能力包）/ **Product Extension**（产品专属扩展，**不缩写为 PEP**）/ **Product Definition** / **Product Distribution**。

三条反命名规则：不把 Platform Core 称作母产品；不把 Forge Engine 当独立母产品或部署到客户现场；PEP 不是无界面的 CI 脚本集合。

## Mock 示例的性质

`examples/` 全部内容为**非正式 Schema、非商业子产品、Mock 测试夹具**：`mock.camera-viewer` 只用于验证第一阶段纵向闭环（Workbench→Definition→Forge→Plan→Mock 构建/测试→Distribution→Manifest/Record），不属于任何正式产品线。
