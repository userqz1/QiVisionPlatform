# DR-PEP-014 — PEP-7 角色合并 Waiver

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-014` |
| Status | **APPROVED** |
| Approval source | Human Architecture Owner 在本任务中发出的明确 Waiver 消息 |
| Effective baseline | `main@0055d9a8ba623c453785900dc7d76b00f61ad5f1`；PEP7-A 批准对象 `b31fa004295c46cfc2689b1ee4ac164dd5fa4160` |
| Human Approver / role | `zqfly` / QiVision Architecture Owner |
| Decided at | `2026-08-24T16:44:45.0591801Z`（批准转录时间） |
| Relation | 仅补充 [DR-PEP-013](./DR-PEP-013.md) 的角色与解锁条件；其范围、波次、Conformance、不变量及不批准项保持不变 |

## 1. 决定

Human Architecture Owner 批准 Codex 在 PEP-7 中合并承担 Builder、Integrator 与自验证角色。Waiver
适用于 `PEP7-A`、`PEP7-B1`、`PEP7-B2`、`PEP7-C0`、`PEP7-C1` 和 `PEP7-D`，并确认
`PEP7-A@b31fa004295c46cfc2689b1ee4ac164dd5fa4160` 可以其 Builder 自验证结果解锁
PEP7-B1、PEP7-B2 与 PEP7-C0。

该 Waiver 不把 Builder 自验证变成独立审查。所有相关结论必须标为
**Human-approved role waiver + Builder self-verification**，不得记录为独立 `Reviewer PASS`。

## 2. 仍然有效的限制

- 不得扩大 DR-PEP-013 的批准范围或改变其 `A → B1/B2/C0 → C1 → D` 解锁关系；
- PEP7-C1 仍必须等待 PEP7-B1 和 C0 安装技术决定；PEP7-D 仍必须等待 B1、B2、C1 齐备；
- 不得推送远程；
- acceptance/self-signed key 不得表述为 commercial/production trust；私钥不得进入仓库、Definition、Plan、
  CLI、日志、Build Record 或 Distribution；
- 不得自行解锁正式 License、C-PLUGIN、Camera Viewer 或其他正式子产品、远程 Forge/云构建、自动更新、
  系统服务、驱动或长期存储迁移；
- 不得修改 DR-PEP-013 保护的既有身份 Golden、发布原子性和长期契约；
- 任一波次若出现无法在批准范围内关闭的 P0/P1，必须停止并升级给 Human Architecture Owner。

## 3. Human Approval

Human Architecture Owner 的批准原文如下：

> 我批准 Codex 在 PEP-7 中承担 Builder、Integrator 与自验证角色 Waiver；适用于 PEP7-A、B1、B2、C0、C1、D。批准 PEP7-A@b31fa004295c46cfc2689b1ee4ac164dd5fa4160 以 Builder 自验证结果解锁 B1、B2、C0。不得把自验证称为独立 Reviewer PASS，不得推送远程或扩大 DR-PEP-013 范围。

本记录只转录并约束上述角色 Waiver，不追加任何 PEP-7 产品、架构或发布语义。
