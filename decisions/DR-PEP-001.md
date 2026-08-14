# DR-PEP-001 — QiVision PEP 母产品架构与 PEP-0 开工边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-001` |
| Status | **APPROVED** |
| Decision scope | QiVision PEP 母产品架构、第一阶段产品边界、OD-PEP-01～06 第一阶段取值、PEP-0 单写者开工边界 |
| Human Approver | `zqfly` |
| Approver role | `QiVision Architecture Owner` |
| Decided at | `2026-08-14T01:07:47Z` |
| Effective architecture/version | `QiVision PEP 总体架构 v1.0` + `PEP Application Contract Gate PEP-0` |
| Supersedes / superseded by | None |

## 1. 被批准的不可变输入

| 字段 | 值 |
|---|---|
| Final approval package | Git commit `f059c78edc33604cb0f0a3ccb075f32f336f3170` |
| Normative semantic snapshot | Git commit `9987503473553976175a058e436a2b2b71c9d1d0` |
| Immutable source snapshot | 上述 Git commit；批准包仅在语义快照之后记录复审结论和 Work Item 状态，未改变规范性语义 |
| Source documents | `docs/pep/QiVision_PEP_总体架构_v1.0_Candidate.md`；`QiVision_PEP_资产模型与产品派生_v0.1.md`；`QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md`；`QiVision_Forge_引擎模块与接口_v0.1.md`；`QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md`；`QiVision_PEP_产品功能与Workbench设计_v0.1.md`；`docs/pep/examples/**`；文档迁移执行方案 |
| Reviewed decisions | 母产品关系、Workbench/Forge/Core 边界、子产品独立性、11 个 Forge 逻辑模块与 Ports、Application Contract、恢复/outbox 语义、Product Definition v0.1 产出门、OD-PEP-01～06、PEP-0 边界 |
| Review references | 实现核心复审 `https://chatgpt.com/c/6a7e299e-67a8-83ea-886f-4df4903dccbc`；产品层复审 `https://chatgpt.com/c/6a7e2c95-25b4-83ea-ad63-a47808cb9967`；两者均 `PASS`、`P0=None`、`P1=None` |
| Approval evidence | Human Architecture Owner 在 Codex 任务中对上述精确 commit 和边界给出明确自然语言批准 |

## 2. 逐项决定

| Decision ID | Outcome | Approved value | Conditions |
|---|---|---|---|
| PEP-REL-01 | APPROVED | QiVision PEP 是内部母产品；PEP Workbench 是其图形界面；QiVision Forge Engine 是其生成核心；Platform Core 是共享运行底座 | Forge 不是 Runtime 层，不进入客户现场 |
| PEP-PRODUCT-01 | APPROVED | 2D、相机、DNN、3D 是未来由 PEP 派生的子产品 | 第一阶段不开发正式子产品和真实相机采集 |
| PEP-DIST-01 | APPROVED | Product Distribution 在客户现场脱离 PEP/Workbench/Forge/内部资产库独立运行 | 生成产品不携带 Forge 或重组/重签名能力 |
| PEP-MODULE-01 | APPROVED | 11 个 Forge 逻辑模块、Owner、依赖和 Ports 以获批语义快照为准 | 语言级签名由 PEP-0 单写者产出；不得由各模块自行分叉 DTO/Schema/Error/Port |
| PEP0-BOUNDARY | APPROVED | 允许启动 F-MODEL、Product Definition v0.1 Schema、Application DTO/API/Ports、Error Registry、身份规范化、状态机、幂等、取消、durable outbox、崩溃恢复 Conformance 与可执行 Golden | PEP-0 保持单一公共模型写者；机器契约合并且 Conformance 通过前不解锁 PEP-1 |
| OD-PEP-01 | APPROVED FOR PHASE 1 | `.NET` 单栈；Domain/Application/Infrastructure 使用当前仓库 `net10.0` 开发基线，Workbench 使用 WPF `net10.0-windows`；Forge 第一阶段为同进程应用服务 | 不决定子产品 Runtime 技术栈，不形成 Windows/.NET 长期支持承诺 |
| OD-PEP-02 | APPROVED FOR PHASE 1 | 仓库内受管目录 + 内容寻址文件区；Definition 使用 Git 工作区；Plan/Operation/Record/Candidate 分区；ReleaseRepo 使用跨进程单写者租约 + 原子发布指针 | Ports 必须隔离物理实现，长期存储产品选型仍未批准 |
| OD-PEP-03 | APPROVED FOR PHASE 1 | 只实现明确标记的 Mock Signer | 不得产生 Production/Trusted 状态；真实密钥/证书/轮换/离线签名未批准 |
| OD-PEP-04 | APPROVED FOR PHASE 1 | 仅保存和校验 License Feature 声明映射 | 不实现真实 License 服务 |
| OD-PEP-05 | APPROVED FOR PHASE 1 | 第一阶段夹具只使用 Mock Studio UI Contribution | 不装载 Runtime Plugin 或 Standalone Service；C-PLUGIN 和 Service Payload Profile 仍未批准 |
| OD-PEP-06 | APPROVED FOR PHASE 1 | PEP-0 先冻结身份/规范化契约与 Golden，再产出内部 Product Definition v0.1 Schema；作者格式可使用 YAML Codec，语义摘要基于 JCS Plan/Identity 投影 | 这是内部开发契约，不是长期客户格式；Schema 消费者开工后变更必须带版本与迁移 |

## 3. 明确未批准

- PEP-1 及以后 Forge 业务模块的正式实现；
- 正式 2D、相机、DNN、3D 子产品和真实相机采集；
- Production/Trusted Signer、正式证书、密钥与 License 服务；
- C-PLUGIN、Standalone Service Payload Profile；
- 数据库/制品库长期选型、分布式构建农场、远程 Forge 服务；
- 对既有 Platform Core、Runtime、Studio 长期契约或技术边界的任何修改。

## 4. 下游落地要求

| 目标 | 必须落地的语义 | 验证入口 | 状态 |
|---|---|---|---|
| PEP-0 公共契约 | Product Definition v0.1 Schema、DTO/API/Ports、Error Registry、身份/JCS/SHA-256、状态和事件 | Schema 正负向向量、Golden 重算、公共 Port 契约测试 | 待实现 |
| PEP-0 恢复语义 | 幂等、取消、durable outbox、Start/Attach/Complete/Publish 恢复 | 状态转换、崩溃注入、重放去重 Conformance | 待实现 |
| PEP-1 解锁门 | 所有 PEP-1 模块消费同一份 PEP-0 机器契约 | PEP-0 机器制品已合并且 Conformance 全部通过 | BLOCKED |

## 5. 人类批准声明

```text
我批准 QiVision PEP 母产品架构候选及 PEP-0 开工边界。
批准输入为最终审批包 commit f059c78edc33604cb0f0a3ccb075f32f336f3170，
规范性语义快照为 commit 9987503473553976175a058e436a2b2b71c9d1d0。

Approver: zqfly
Role: QiVision Architecture Owner
UTC timestamp: 2026-08-14T01:07:47Z
Approval reference/signature method: Codex 任务中由 Human Architecture Owner 发出的明确批准消息
```

## 6. 后续替代

本记录发布后不原地改写。纠正、撤销或改变条件时创建新的 Decision Record，并显式 `supersedes` 本记录。
