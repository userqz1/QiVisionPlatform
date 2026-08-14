# QiVision PEP 文档迁移执行方案

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_PEP_文档迁移执行方案_v0.1` |
| 状态 | **EXECUTED**；根据 [DR-PEP-001](../../../decisions/DR-PEP-001.md) 一次性完成权威层级、定位声明和索引迁移 |
| 前提 | `docs/pep/` 候选集（WI-PEP-MOTHER-PRODUCT-V1-001）通过架构语义审核并获批准 |
| 原则 | 已批准契约与 Decision Record 逐字不动；不删除任何文件；旧文档降级/归档均以"加声明+改索引"实现，历史可追溯 |

---

## 1. 权威次序变更（目标态）

| 次序 | 批准前（现状） | 批准后（目标） |
|---|---|---|
| 1 | `docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md`（最高架构） | **`docs/pep/QiVision_PEP_总体架构_v1.0.md`**（最高产品/架构主干） |
| 2 | 各领域架构文档 | 原 v0.4 总体架构**降级重定位为 Platform Core 架构**（PEP 视角下的平台底座内部架构） |
| 3 | 契约/Decision Record | 不变（逐字不动） |

## 2. main 既有文档逐份处置

处置动作词汇：**保留**（不动或仅入口调整）／**降级重定位**（加定位声明，权威次序下移）／**吸收后归档**（内容已被新候选承载，正文标注 Superseded 指向新权威）／**仅加入口**（正文不动，加一段指向 `docs/pep/` 的指针）。

### 2.1 `docs/architecture/`

| 文件 | 处置 | 具体动作（执行 WI 逐条落实） |
|---|---|---|
| `QiVision通用视觉平台_总体架构设计_v0.4.md` | **降级重定位** | 头部加定位声明："PEP 总体架构批准后，本文档定位为 Platform Core（平台底座）架构"；§4 既有 PEP 段落改指 `docs/pep/`；不改正文其余内容 |
| `QiVision_产品平台与产品派生架构_v0.1.md`（main 早期版本，旧命名） | **吸收后归档** | 该文件仍用旧命名（Product Factory；且以 "PEP" 缩写 **Product Extension Package**，与新命名 PEP=Product Engineering Platform 冲突）。动作：头部加 Superseded 声明指向 `docs/pep/QiVision_PEP_资产模型与产品派生_v0.1.md`；显式登记缩写冲突，声明新命名体系下 Product Extension 一律不缩写为 PEP；正文不改写（保留历史） |
| `QiVision_平台实现架构与接口总览_v0.1.md` | **仅加入口** | §1 加一段最小指针：Platform Core 的源码/模块/契约经平台 CI 形成 Platform Release 与 Capability Catalog，再由 PEP 消费；指向 `docs/pep/`。（冻结分支 `fd9dbb6` 曾做过同位置编辑，**不合并**该分支，按本方案重做最小版） |
| `QiVision_模块边界与依赖规则_v0.1.md` | 保留 | 不动 |
| `QiVision_数据模型与数据管理架构_v0.1.md` | 保留 | 不动（DM-1~16 语义被资产模型文档只读引用） |
| `QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md` | **仅加入口** | §3.3 加一句：Studio 产品形态由 PEP 派生决定（同上，不合并 `fd9dbb6`，重做最小版） |
| `QiVision_Workflow/Project_Recipe/Platform_Protocol/Plugin_Contract_Minimal_Candidate_v0.1.md`（4 份） | 保留 | 逐字不动 |
| `QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md` | 保留 | 逐字不动 |
| `QiVision_Data_Contract_Specification_v1.0.md` | 保留 | 批准契约，逐字不动 |
| `QiVision_Gate_A_实施准备与任务依赖_v0.1.md` | 保留 | 不动（Gate 语义不因文档迁移变化） |
| `QiVision_3D_Viewer架构与验证方案_v0.1.md`、`QiVision_硬件集成层架构_v0.1.md`、`QiVision第三方插件体系设计_v0.1.md`、`QiVision_AI协作开发与审查规范_v0.1.md`、`商业工业视觉平台_跨平台策略调研_v0.1.md` | 保留 | 仅在 README 索引中按新层级归类（领域/调研层） |
| `README.md`（architecture 索引） | 索引更新 | 权威次序按 §1 改写；修正仍用旧术语的行（如"内部Product Factory…"行）；`docs/pep/` 列为最高架构入口 |
| `drafts/QiVision_现有设计文档整合盘点.md` | 保留 | 加一行声明：其"产品平台"相关结论以 `docs/pep/` 为准 |
| `decisions/`（9 份 DR）、`templates/`、`reviews/` | 保留 | 逐字不动 |

### 2.2 仓库其他位置

| 文件 | 处置 | 具体动作 |
|---|---|---|
| 根 `README.md` | 索引更新 | 加"QiVision PEP（母产品）"一句话定义与 `docs/pep/` 入口；文档权威次序段同步 §1 |
| 根 `AGENTS.md` | 文档地图更新 | 文档地图加入 `docs/pep/`（批准后最高产品/架构入口）；权威次序改为 PEP→Platform Core→批准契约/领域模块；已批准契约状态与不变量**不改语义只改归属层级** |
| `docs/modules/README.md` | 保留 | 不动（R-\* 模块状态与 PEP 文档层无耦合） |
| `decisions/DR-RDEV-001.md` | 保留 | 逐字不动 |
| `contracts/**` | 保留 | 逐字不动 |
| `docs/work-items/**` | 保留 | 历史 WI 不动 |

## 3. 冻结分支 `claude/docs-product-platform-001@fd9dbb6` 处置

该分支**永不合并**。其内容按下表逐项吸收或由 Git 分支保留；不再导出第二套归档文档，避免形成新的阅读入口：

| fd9dbb6 内容 | 处置 | 去向 |
|---|---|---|
| `QiVision_产品平台与产品派生架构_v0.1.md`（PEP 命名修订版，四轮审查后） | **已吸收** | 对象模型/封套五要素/四轮语义结论 → `docs/pep/QiVision_PEP_资产模型与产品派生_v0.1.md`；生成链路 → PEP 总体架构 §5 与 Forge 引擎文档 |
| `QiVision_产品定义与产品族_v0.1.md` | **部分吸收** | 命名表 → PEP 总体架构 §1；P1~P4+OEM 矩阵 → 总体架构 §9 未来产品线（保持"未来子产品"定位）；用户旅程 → Workbench 设计 §6。未吸收的市场化细节随分支归档 |
| `drafts/QiVision_PEP文档收敛_v0.1.md`（T1~T8） | Git 留存 | 执行记录仅随冻结分支保留，不进入 main 文档索引 |
| 对 README/总体架构/实现架构总览/WPF 文档的 5 处编辑 | **不合并，重做** | 按 §2.1 的"仅加入口/降级重定位"动作重新实现最小版，避免带入分支其余内容 |
| `WI-DOCS-PEP-NAMING-001` | Git 留存 | 随分支保留 |

**取代声明**（与 WI §5 一致）：`fd9dbb6` 中"先做 2~3 个产品、后建 configurator"的排序结论被本候选取代——Workbench 是母产品的图形界面本体，第一阶段即须交付最小 Workbench（PEP 总体架构 §9 已登记此取代关系）。

## 4. 执行顺序（批准后一个集成 WI 完成）

1. 创建一份 PEP Architecture Decision Record，绑定获批候选 commit/哈希与第一阶段 OD-PEP-01~06 取值；
2. 将 `QiVision_PEP_总体架构_v1.0_Candidate.md` 转正为 `QiVision_PEP_总体架构_v1.0.md`，一次性更新本候选集内链接；
3. 完成 §1、§2 的定位声明和 README 索引调整；根 `AGENTS.md` 只改权威层级/文档地图，不重写技术不变量；
4. `fd9dbb6` 只保留为 Git 历史输入，不导出 archive、不形成第二入口；
5. 运行一次链接/旧术语/权威冲突检查后结束文档迁移，立即建立 PEP-0 代码 Work Item。

不再拆成 A/B/C 三轮文档工作，也不为迁移结果增加新的说明文档。若根 `AGENTS.md` 变更需要单独提交，可在同一 Work Item 内由 Integrator 分提交完成，不重新启动产品语义评审。

## 5. 执行结果

[DR-PEP-001](../../../decisions/DR-PEP-001.md) 发布后，总体架构已转正，Platform Core 定位、历史产品平台归档声明、实现/WPF 入口、根 README/AGENTS 和架构索引已同步。`fd9dbb6` 仍只作 Git 历史输入，没有形成第二权威入口。

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 | 首版并经收口：权威次序目标态；main 逐份处置表；fd9dbb6 只作 Git 留存；批准后单一集成 WI 完成迁移并立即转入 PEP-0 代码 |
