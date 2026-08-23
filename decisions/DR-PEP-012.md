# DR-PEP-012 — PEP-6 角色合并 Waiver

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-012` |
| Status | **APPROVED** |
| Approval source | Human Architecture Owner 在本任务中发出的明确 Waiver 消息 |
| Effective baseline | `main@5a7ef9293a891c002df5d15c6f99d2290a41b2af` |
| Human Approver / role | `zqfly` / QiVision Architecture Owner |
| Decided at | `2026-08-23T18:47:36Z`（批准转录时间） |
| Relation | 仅补充 DR-PEP-011 §4 的 PEP-6 角色条件；DR-PEP-011 的范围、波次、不变量和不批准项保持不变 |

## 1. 决定

Human Architecture Owner 批准 Codex 在 PEP-6 中合并承担 Builder、Integrator 与自验证角色。Waiver
适用于 `PEP6-A`、`PEP6-B`、`PEP6-C1`、`PEP6-C2` 和 `PEP6-D`，使这些波次可以在满足各自批准写集、
实施顺序和 Conformance 后由 Codex 连续完成本地实现、集成与本地 Git 收口。

该 Waiver 不把 Builder 自验证变成独立审查。所有实现证据必须标为
**Human-approved role waiver + Builder self-verification**，不得记录为独立 `Reviewer PASS`。

## 2. 仍然有效的限制

- 不得扩大 DR-PEP-011 的批准范围；
- 不得跳过 `A → B`、`C1 → C2 → D` 的语义前置条件；前置候选必须先完成自验证并本地合并；
- 不得推送远程；
- 不得自行解锁真实签名、正式 License、C-PLUGIN、真实构建工具链或正式子产品；
- 不得修改 DR-PEP-011 明确保护的长期契约、身份 Golden、Manifest 投影或既有发布原子性；
- 任一波次若出现无法在批准范围内关闭的 P0/P1，必须停止并升级给 Human Architecture Owner。

## 3. Human Approval

Human Architecture Owner 的批准原文如下：

> 我批准 Codex 在 PEP-6 中承担 Builder、Integrator 与自验证角色 Waiver；适用于 PEP6-A、B、C1、C2、D，但不得把自验证称为独立 Reviewer PASS，不得推送远程或扩大 DR-PEP-011 范围。

本记录只转录并约束上述角色 Waiver，不追加任何 PEP-6 产品或架构语义。
