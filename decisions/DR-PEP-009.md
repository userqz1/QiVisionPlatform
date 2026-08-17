# DR-PEP-009 — PEP-4 F-CLI 与正式 Workbench 开工边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-009` |
| Status | **DRAFT · NOT APPROVED** |
| Candidate input | 待本候选提交后填写 |
| Effective baseline | `main@ee813cb3f91129721588b360b051c7ec56d0bd1b` |
| Human Approver / role | `<PENDING>` / `<PENDING>` |
| Decided at | `<PENDING UTC>` |
| Relation | 在 DR-PEP-001/005～008 与已完成 PEP-3 之上 additive 解锁 PEP-4；其余决定不变 |

## 1. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | PEP4-A 先建立唯一正式 Host，并收口 analysis digest、Finding severity、类型化 Record 与现场定位符反查 | **PENDING** |
| 2 | Workbench 九行显示九个契约 stage，不冻结 Spike 七行分组 | **PENDING** |
| 3 | F-CLI 只消费唯一 `IForgeApplication`，提供人类输出和 `--json` | **PENDING** |
| 4 | 正式 Workbench 采用 .NET 10/WPF，并从 Spike 选择性迁移而非引用 Spike | **PENDING** |
| 5 | Claude 构建 Workbench、Codex 构建 F-CLI，实施写集互斥并交叉审查 | **PENDING** |
| 6 | PEP4-D 以同一 fixture 验证 CLI/Workbench 的身份、状态、错误与发布结果一致 | **PENDING** |

详细范围、必需 Conformance、实施顺序和不批准项以
[WI-PEP4-START-CLOSURE-001](../docs/work-items/WI-PEP4-START-CLOSURE-001.md)为准。

## 2. 不批准

不批准 PEP-5、正式子产品、真实签名/License/Plugin/构建工具链、长期存储、远程服务，或对
Platform Core、Runtime、Studio 与 PEP-3 已批准语义的修改。批准本记录也不等于批准任何尚未通过
独立审查的 PEP4-A/B/C/D 实现。

## 3. Human Approval

尚未发生。不得预填 `APPROVED`、批准人、时间或批准 Outcome。
