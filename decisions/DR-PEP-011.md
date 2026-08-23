# DR-PEP-011 — PEP-6 首个派生产品试用就绪边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-011` |
| Status | **APPROVED** |
| Candidate input | `857dcfa071e3130e3cc75cdfba96771add251292` |
| Effective baseline | `main@9a1995098ecf6eb79840996d363363c846380cf8` |
| Human Approver / role | `zqfly` / QiVision Architecture Owner |
| Decided at | `2026-08-23T17:26:20Z` |
| Relation | 在 DR-PEP-001/005～010 和已完成 PEP-5 之上 additive 定义试用就绪边界；其余决定不变 |

## 1. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | 四组只读运维查询，关闭 Workbench 已登记的历史、发布反查、Plan 视图与 Release 能力索引缺口 | **APPROVED** |
| 2 | 文件锁只重试真实竞争，新增稳定 `PEP.STORAGE.IO_FAILURE` 与只读 Host 健康快照 | **APPROVED** |
| 3 | 零 PEP 依赖的 Product Lifecycle Kit：不可变并存版本、验证后激活、稳定 launcher 与显式回滚 | **APPROVED** |
| 4 | PEP 只负责派生/发布/导出带公开 binding 回声的交接包；PEP 离线后由 productctl 承担试用机安装、激活和回滚 | **APPROVED** |
| 5 | 双版本离线运行、四崩溃窗口、篡改与路径安全的端到端 Conformance | **APPROVED** |
| 6 | PEP6-A→B→C1/C2→D 的单写者顺序和 F3 审查纪律 | **APPROVED** |

完整范围、接口方向、不变量、实施顺序和验收以
[WI-PEP6-START-CLOSURE-001](../docs/work-items/WI-PEP6-START-CLOSURE-001.md)为准。

## 2. 不批准

本记录不批准正式子产品、真实签名/License/C-PLUGIN、真实构建工具链、商业安装/卸载、自动或联网更新、
静默安装、驱动与系统服务、自包含 Runtime、跨平台安装、远程 Forge、长期数据库/制品库，以及对
Platform Core、Runtime、Studio、长期契约、身份 Golden、Manifest 投影或发布原子性的修改。

## 3. 依据与代价

PEP-5 的目录导出证明了独立运行，但没有定义重启后的运维查询、永久 I/O 故障、已安装版本身份或原子回滚。
候选选择零 PEP 依赖的 productctl/launcher、目录型并存版本与单一激活指针，避免把 PEP 带到试用现场，
也不在试用阶段引入 MSI、系统服务或删除策略。代价是安装根仍由内部人员首次显式配置，目标机必须预装
兼容 .NET Runtime，且本阶段不处理操作系统集成或断电后的目录元数据持久性证明。

## 4. 审查与批准门

本候选固定为 `F3`。Reviewer PASS 不能替代 Human Approval。若 Builder、Integrator 和 Reviewer 角色发生
合并，必须由 Human Architecture Owner 针对本记录另行给出精确 Waiver；DR-PEP-010 的 PEP-5 Waiver
不得沿用。

## 5. Human Approval

Human Architecture Owner 在 Builder 会话中发出以下明确批准消息，原文记录如下：

> 我批准 DR-PEP-011，批准输入为 commit 857dcfa071e3130e3cc75cdfba96771add251292；批准范围、实施波次、Conformance、Product Lifecycle Kit 边界与不批准项，以 WI-PEP6-START-CLOSURE-001 和 DR-PEP-011 候选为准。批准人 zqfly，角色 QiVision Architecture Owner。

本记录只批准上述候选范围，不授予 Builder、Integrator、Reviewer 角色合并 Waiver。实现仍须遵守 §4 的角色纪律。
