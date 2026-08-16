# DR-PEP-007 — Derivation 成功提交与取消线性化

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-007` |
| Status | **APPROVED** |
| Decision scope | PEP3-D Candidate sealed 后成功提交与并发取消的唯一线性化规则 |
| Human Approver | `zqfly` |
| Approver role | `QiVision Architecture Owner` |
| Decided at | `2026-08-16T07:50:52Z` |
| Approval input | `20b47352543af449e93f82eb157141a66bf0092c` |
| Effective baseline | `main@4f30864a594c02f5c85587dffda7dc07188e0609` |
| Supersedes / superseded by | 补充 DR-PEP-005/006；其余决定不变 |

## 1. 问题与依据

实现 F-PIPELINE 时复现：succeeded Record 定稿与取消 Operation CAS 位于两个持久化边界，
当前没有共同线性化点。取消若夹在 Record 定稿与 Operation succeeded 之间，将产生不可恢复的
Record/Operation 终态矛盾。完整失败序列与候选见
[WI-PEP3-D-SUCCESS-COMMIT-001](../docs/work-items/WI-PEP3-D-SUCCESS-COMMIT-001.md)。

## 2. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | owner-fenced `running → running/finalize_record` 是成功提交意图线性化点 | **APPROVED** |
| 2 | 仅 sealed Candidate + append-once Candidate fact + Package/Conformance PASS 后可进入 | **APPROVED** |
| 3 | 取消先赢则 `cancel_requested`；提交先赢则取消返回 `SuccessCommitStarted` 且零写入 | **APPROVED** |
| 4 | 不放开 `cancel_requested → succeeded` | **APPROVED** |
| 5 | 两个崩溃窗口分别恢复为 succeeded 或 quarantine + failed/process_lost | **APPROVED** |
| 6 | Publish/Release/身份/Manifest/Golden 不变 | **APPROVED** |

## 3. 实施顺序

1. 独立 Reviewer 只读审查本候选；
2. Human Architecture Owner 批准固定 commit；
3. 单一 Contract Editor 修改 DTO、内存/文件 Store、Application Contract 与 Conformance；
4. 独立有限复审 PASS 后合并；
5. F-PIPELINE 从新 main 继续，不自行扩张公共面。

## 4. 不批准

不批准 `cancel_requested → succeeded`、新的终态、跨 Store 伪事务、Candidate/Publish 语义修改、
PEP3-E、Workbench 或具体超时数值。

## 5. Human Approval

Human Architecture Owner 在 Builder 会话中明确批准：

> 我批准 DR-PEP-007：Derivation 成功提交与取消线性化，批准输入为 commit 20b47352543af449e93f82eb157141a66bf0092c；批准范围、约束、Conformance 与不批准项以 WI-PEP3-D-SUCCESS-COMMIT-001 和 DR-PEP-007 候选为准。批准人 zqfly，角色 QiVision Architecture Owner
