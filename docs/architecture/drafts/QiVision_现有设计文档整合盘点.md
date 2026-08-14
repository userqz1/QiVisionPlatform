# QiVision 现有设计文档整合盘点

| 项目 | 内容 |
|---|---|
| 文档 | `drafts/QiVision_现有设计文档整合盘点.md` |
| 状态 | Draft；**只盘点与建议，本轮不执行任何删除、移动、改名或状态变更** |
| 盘点快照 | `main@07881cc6dbdecfc35aa72fc786221c284f1cd2f8`（含 Gate A 收口批次） |
| 旧目录 | `Desktop/QiVision软件平台设计` 只读参考；与 main 冲突时**以 main 为事实**，冲突在 §8 登记 |
| 方法 | 逐份登记：当前权威职责 / 重复 / 过期 / 建议 / 目标权威 / 修改或删除前需保留的唯一证据 |

> **后续权威声明**：本盘点的“产品平台”相关结论已由 [QiVision PEP 权威文档集](../../pep/README.md) 取代；本文仅作迁移输入，不再决定产品层级。

## 0. 分类建议定义

| 建议 | 含义 | 本轮出现次数 |
|---|---|---:|
| **Keep** | 职责当前有效，无需动作 | 多数 |
| **Modify** | 局部过期或破损，需一次受控修订（多数已在合并批准语中指派） | 4 |
| **Merge** | 职责与他文重叠，建议并入目标权威后归档来源 | 1（旧目录孤本） |
| **Archive** | 使命已完成，保留为历史证据并移出活跃导航 | 3 |
| **Delete Candidate** | 无保留价值 | **0**（本轮不提名任何仓库文件删除） |

---

## 1. docs/architecture 正文（15 份 + 3 份入口/索引）

| 文档 | 当前权威职责 | 重复 | 过期 | 建议 | 目标权威 / 需保留证据 |
|---|---|---|---|---|---|
| 总体架构设计 v0.4 | **唯一 L0 架构主干**：决策登记表、六层结构、五项契约清单、阶段划分、按工作项准入模型（本批次已修订 §2） | 与 WPF 方案在 D1 依据、进程架构、预览路径三处重叠（见 §7 热点 H2） | 否（准入修订后为当前） | **Keep** | 自身即权威；D1 依据存档段保留 |
| Data Contract Specification v1.0 | **已批准长期规格**（DC-1～14） | 与数据模型 v0.1 共享概念词汇；职责已由后者 §2 显式切分（"不是第六项契约"） | 否 | **Keep** | DR-DC-S/T-001 及批准哈希；共享概念以本规格为准（H3） |
| 数据模型与数据管理架构 v0.1 | DM-1～16 批准载体；数据生命周期/资源池/存储分层 L2 | 同上（H3，方向相反） | 否 | **Keep** | DR-DM-L/E/S-001 批准输入哈希 |
| Workflow Contract Gate A 快照 v0.1 | C-WORKFLOW A-102 批准范围 | 无 | 否（明示"不是完整 v1.0"） | **Keep** | DR-WORKFLOW-GATEA-001 |
| Project/Recipe Contract Gate A 快照 v0.1 | C-PROJECT A-103 批准范围 | 无 | 否 | **Keep** | DR-PROJECT-GATEA-001 |
| Platform Protocol Gate A 快照 v0.1 | C-PROTOCOL A-104 批准范围 | 无 | 否 | **Keep** | DR-PROTOCOL-GATEA-001 |
| WPF 与 C++ Runtime 技术方案 v0.1 | Studio 域 L2：模块划分、MVVM、画布、预览、2D/3D Viewer 分阶段、组件选型 | **H2**：§2（为何 WPF）复述 L0 D1 依据；§8 进程与通信与 L0 §6 重叠；§9 预览与 L0 §8 重叠 | 局部（§2 属决策存档性质，未随 L0 D1 存档段同步） | **Modify**（低优先级：重叠三节改为引用 L0 + 只保留 Studio 侧增量） | 目标权威：L0 总体架构；修订前保留现 §2 全文（D1 评估 4.05:3.55 的原始表述是决策证据） |
| 3D Viewer 架构与验证方案 v0.1 | 3D 域 L2：D8-A 已批边界（含 Transport）、D8-B 待实测、验证矩阵 | 无（Transport 范围与 L0 的冲突已由 DR-D8-A-001 + 修订闭合） | 否 | **Keep** | RV-D8A-001（历史 Finding）与 DR-D8-A-001 |
| 第三方插件体系设计 v0.1 | 插件域 L2：五类插件、信任分级、隔离、包格式、授权与供应链 | **H1**：与硬件集成层、Device Profile 构成三文簇，能力组合/生命周期/包与信任三个交叠带 | 否，但其 §7"公共 ABI 设计"在 C-PLUGIN 契约落地前是唯一 ABI 论述，权威性需在契约成文时移交 | **Keep**（H1 见 §7 处置建议） | C-PLUGIN 成文时，本文 §7/§9/§12 是主要输入，移交前不得改写 |
| 硬件集成层架构 v0.1 | 设备域 L2：R-DEVICE、能力组合、Session/代次、采集、触发、工业 I/O | **H1** | 否 | **Keep** | 同上；§4 能力组合模型与 Device Profile §2-3 的对应关系表 |
| Device & Industrial I/O Plugin Profile 最小候选 v0.1 | C-PLUGIN 下硬件 Profile 评审靶子（20 项 Conformance、6 开放项，未批准） | **H1** | 否（明示未批准） | **Keep** | 评审记录；不得在 C-PLUGIN 空缺期被当作已批准 ABI 引用 |
| 模块边界与依赖规则 v0.1 | 26 模块、允许/禁止依赖、写入所有权 | 无 | 否 | **Keep** | 依赖 DAG 与禁止规则是多份 DR 的裁决基础 |
| AI 协作开发与审查规范 v0.1 | 协作/审查 L2：角色、写集、证据、Review Eval、停止条件 | 与根 AGENTS.md 为"规范↔摘要"关系，非重复 | 否 | **Keep** | §11/§12 是 P-003 语料的语义权威 |
| Gate A 实施准备与任务依赖 v0.1 | Gate A 准备计划：全局门+局部门、任务 DAG、A-2xx 准入矩阵 | 无 | 否（准入修订即本批次产物） | **Keep** | 人类批准语（含入口模型修订确认） |
| 商业平台跨平台策略调研 v0.1 | 调研证据（HALCON/MERLIC/Cognex 等，资料截至 2026-08） | 无 | **是**（调研时效性；README 已注明"立项前需复核"） | **Archive**（保留为 D1/D2 决策证据，移出活跃导航；调研资料不进入规范继承链） | 归档时保留原文与"资料截至"标注；旧目录副本与 main 一致（唯一一份） |
| README.md（docs/architecture） | 目录索引与当前决策摘要 | 无 | **局部**：Gate A 行仍写"尚未开工"，未反映按工作项准入与批次合入 | **Modify**（单行级更新，与已指派的批次后修订合并执行） | 无需保留（索引性质） |
| AGENTS.md（docs/architecture） | 架构目录的 Agent 规则（本批次已同步准入边界） | 无 | 否 | **Keep** | — |
| CLAUDE.md（docs/architecture） | 入口指针 | 无 | 否 | **Keep** | — |

## 2. decisions/（9 份，全部 APPROVED）

| 组 | 职责 | 建议 |
|---|---|---|
| DR-DC-S/T、DR-DM-L/E/S、DR-WORKFLOW/PROJECT/PROTOCOL-GATEA、DR-D8-A（共 9 份） | 人类批准记录，**不可变证据** | **Keep**（永不 Modify；后续决策以新 DR 叠加，不改旧 DR） |

## 3. reviews/ 与 templates/

| 文档 | 职责 | 建议 |
|---|---|---|
| reviews/D8-A/RV-D8A-001.md | D8-A 独立审查记录（其 Transport Finding 已被 DR 闭合） | **Keep**（证据） |
| templates/（MODULE / WORK_ITEM / REVIEW_REPORT / DECISION_RECORD，4 份） | 标准格式 | **Keep** |

## 4. docs/modules/

| 文档 | 职责 | 过期 | 建议 |
|---|---|---|---|
| R-BASE/MODULE.md、R-BUFFER/MODULE.md | L3 模块候选（Proposed，未批准） | 否；注意 R-BUFFER §6.1 状态机正被 Spike 检验（abandon 与 generation 语义已产生一项待裁定偏差，见 Spike 复审记录） | **Keep**；Spike 裁定后可能触发一次受控 Modify |
| R-BASE/RBASE_ADMISSION_RECORD_TEMPLATE.md | 准入记录模板 | 否 | **Keep** |

## 5. docs/gates/（按组）

| 文档/组 | 职责 | 过期 | 建议 | 需保留证据 |
|---|---|---|---|---|
| preparation/GATE_A_ENTRY_STATUS.md | 入口证据台账 | **是**：快照指针仍写 `main@8f44a96`；#8"main 没有权威 Registry"、G-03 理由中"main 尚无首批种子"两处在批次合入后已失真（**结论仍保守正确**，仅理由文字过期） | **Modify**（已在合并批准语中指派；只更新指针与理由文字，不改任何状态结论） | 修订前保留当前版本（它是批准时点的状态快照） |
| preparation/ 其余（README、P004_READINESS\*、ATTESTATIONS、EVIDENCE_MANIFEST、APPROVAL_PACKAGE、CANDIDATE_HASHES） | P-004 权威导航/生成物/批准证据 | 否（P004_READINESS 为生成物，由工具守护） | **Keep** | 批准包与哈希不可变 |
| environment/ENVIRONMENT_INVENTORY.md | 环境事实索引 | **是**：§6 首句在交叉修复中被拼接破损（"并由…当前合并候选由…"） | **Modify**（已指派；单句修复） | 破损句的两个来源版本（v1 指向与 v2 指向）都在 Git 历史 |
| environment/manifests/、test-data/、review-eval/ | 事实实例与基线 | 否 | **Keep**（review-eval 语料中 SEED-004 注释回退一项已在批准语指派定性，属数据非文档） | — |
| integration/EVIDENCE_MANIFEST_SPEC_v0.1.md | 证据清单规范 v1（**已被 v0.2 取代**） | 是（被取代） | **Archive**——但**必须等待**：main 上仍有两份 v1 格式清单（P004/P003_EVIDENCE_MANIFEST.json）引用该 schema；迁移完成前 Keep | v1 清单与规范必须同存亡；迁移记录 |
| integration/EVIDENCE_MANIFEST_SPEC_v0.2.md | 证据清单规范现行权威 | 否 | **Keep** | — |
| integration/CLAUDE_TERRA_BATCH_1_REVIEW_PLAN.md | 首批集成的审查计划（状态"Ready"，批次早已完成） | **是**（使命完成，状态字段失真） | **Archive** | 作为首批集成方法的历史记录整体保留 |
| integration/ 其余（模板、P-002 evidence summary） | 集成模板与证据 | 否 | **Keep** | — |
| P-002/P-002_BOOTSTRAP_EVIDENCE.md | Bootstrap 证据 | 否 | **Keep** | 不可变 |

## 6. docs/work-items/（26 份）与 contracts/ 文档

| 组 | 职责 | 建议 |
|---|---|---|
| work-items/（README + 25 份 WI） | 任务卡与历史记录；README 由准入批次更新 | **Keep**（全部为过程证据；已完成者天然归档于原位，本轮不迁移）。注意 5 份对应未合分支的 WI（DOC-VIS、HW-ARCH、RBASE\*、RBUFFER-MOD、STUDIO-UI-ARCH）状态为候选，消费其分支前须按 GATE_A_ENTRY_STATUS 的"未合并候选盘点"核对 |
| contracts/\*/README.md（4 份） | 契约目录导航 | **Keep** |
| contracts/plugin/ | **只有 `.gitkeep`** —— 五项契约唯一零制品者 | 非文档问题，登记为结构缺口：已在《产品平台与产品派生架构 v0.1》OD-PP-02 与热点 H1 引用 |

---

## 7. 重复与漂移热点汇总

| 热点 | 涉及 | 性质 | 建议处置顺序 |
|---|---|---|---|
| **H1 插件三文簇** | 插件体系设计 / 硬件集成层 / Device Profile + 空的 contracts/plugin | 三份候选各自论述能力组合、生命周期、包与信任，**没有契约制品做仲裁**；当前靠明示状态避免冲突，C-PLUGIN 成文前是最大漂移风险 | C-PLUGIN 契约成文时一次性划界：ABI/Manifest 语义入契约，三文各留领域增量；在此之前**三文都不改** |
| **H2 Studio 双写** | WPF 方案 §2/§8/§9 vs 总体架构 §19/§6/§8 | 同一事实两处成文；已出现措辞漂移苗头（D1 依据两版详略不一） | 低优先级 Modify：WPF 方案改引用 + 增量；以 L0 为准 |
| **H3 数据双规格** | Data Contract v1.0 vs 数据模型 v0.1 | 职责已显式切分但共享概念词汇（类型、标识）散在两文 | 无需合并；约定共享概念**以 v1.0 规格为准**，数据模型后续修订时逐步改为引用 |
| **H4 证据规范双版本** | EVIDENCE_MANIFEST_SPEC v0.1 vs v0.2 | 正常代际，但 v1 清单未迁移 | 迁移两份 v1 清单 → Archive v0.1（见 §5） |
| **H5 台账陈旧断言** | GATE_A_ENTRY_STATUS、ENVIRONMENT_INVENTORY、README 索引 | 批次合入的机械性滞后，均已指派 | 合并为一个批次后修订 WI 执行 |

## 8. 旧目录冲突登记（以 main 为事实）

对 `Desktop/QiVision软件平台设计` 顶层 17 份 .md 与 main 同名文件做 SHA-256 对比：

| 冲突类别 | 文件 | 事实 | 处置建议 |
|---|---|---|---|
| **陈旧副本**（8 份不同 + 6 份未列出但同理） | 总体架构、模块边界、数据模型、Gate A、WPF 方案、3D Viewer、插件体系、AI 规范（均**与 main 不同**；main 含批准状态与准入修订，旧副本停留在早期版本） | main 为唯一事实 | 旧目录**整体只读封存**，不再新增或修改内容；不逐份修复旧副本 |
| 一致副本 | 商业调研（哈希一致，唯一一份） | 无冲突 | 随归档建议处理 |
| **孤本一：过期前代** | `QiVision_Data_Contract_Specification_v0.1.md`（477 行） | main 已有 v1.0 批准版；v0.1 从未入库 | 不入库；若 v0.1→v1.0 的演化证据有价值，以 Git 历史外部归档，不进 main |
| **孤本二：未入库草案** | `QiVision_架构文档体系与设计交付规范_v0.1.md`（247 行：L0–L5 权威层级、产品平台定位、六对象区分、收口规则） | main 无对应文档；其 §3 产品平台内容**已被本批次《产品平台与产品派生架构 v0.1》吸收并扩展** | **Merge**：§3 已完成吸收（目标权威=产品平台架构 v0.1）；其余 L0–L5 层级表与收口规则**有独立价值**，建议后续以独立 Work Item 评审入库（候选目标：README 或独立 L0 附属文档）。入库前旧稿保持只读，作为吸收证据保留 |
| 过程残留 | dcs-\*/p0042-\*/rem004-\*/overnight-\*/staging 等 20 余个目录 | 均为历史 worktree/staging 产物，对应内容已入库或已被取代 | 只读封存；清理不在本轮，若清理需先核对 `.worktrees` 中活跃工作树 |

## 9. 本轮不执行的原因与建议顺序

本轮按任务约束**零执行**（不删除、不移动、不改名、不改状态、不动契约语义、不加 Gate）。建议的后续执行顺序，供 Integrator 排期：

1. **已指派项打包执行**（H5：台账指针、ENVIRONMENT_INVENTORY 断句、README 单行、SEED-004 定性）——一个小型 WI，纯机械修订；
2. **v1 证据清单迁移** → Archive SPEC v0.1（H4）；
3. **CLAUDE_TERRA_BATCH_1_REVIEW_PLAN 与商业调研归档**（低风险，各自独立）；
4. **旧目录孤本二的层级表入库评审**（独立 WI，人类裁决其 L0–L5 表是否成为正式权威）；
5. **H2 Studio 双写修订**（低优先级，等 Studio 域下次实质修订时顺带）；
6. **H1 插件三文簇**：不主动动，等 C-PLUGIN 契约工作启动时作为输入一次性划界。

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1（Draft） | 首版盘点：main@07881cc 全量 doc 清单逐份/逐组登记；5 个热点；旧目录 17 份顶层文件哈希对比与两份孤本处置建议；零执行声明与后续顺序建议 |
