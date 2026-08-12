# DR-DM-E-001 — 交付、执行事实与崩溃边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-DM-E-001` |
| Status | **DRAFT · NOT APPROVED** |
| Decision scope | `DM-6`、`DM-9`、`DM-10`、`DM-15` |
| Human Approver | — |
| Approver role | — |
| Decided at | — |
| Effective contract/version | 待批准后形成DM-E Gate A快照 |
| Supersedes | None |

## 1. 待绑定的不可变输入

| 字段 | 值 |
|---|---|
| Source document | `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` |
| Candidate commit | `782284a2c7eadea5e3d0a177750276304b0e969c` |
| Source SHA-256 | `704ac319aa469497e29423c15912efe939070979244bbad19367436d9bb7a8f4` |
| Hash manifest | [Gate A候选哈希清单](../../gates/preparation/GATE_A_CANDIDATE_HASHES.md) |
| Reviewed decisions | DM-6、DM-9、DM-10、DM-15 |
| Review Report | **待独立Sol XHigh Reviewer；必须审候选commit，不得审本草稿的后续批准元信息** |

## 2. 逐项候选决定

| Decision | Outcome | 候选批准值 | 明确排除 |
|---|---|---|---|
| DM-6 | DRAFT | 七类标准Profile Registry；有界Admission与Completion分离；多输入记录实际选择；ExternalEffect采用单调追加事实 | 队列容量、Deadline数值、调度/线程实现、Plugin确认实现 |
| DM-9 | DRAFT | Started先于Running可见；Run事件append/finalize、幂等、缺口可见；唯一终态；Amendment不覆盖历史 | 数据库/WAL产品、断电级默认承诺、RunRecord物理Schema |
| DM-10 | DRAFT | Required/Best-effort分离；Required accepted绑定容量承诺；完整性按逻辑项；EvidenceGap正式化 | Recording文件格式、压缩、容量数值、默认persist-before-actuate |
| DM-15 | DRAFT | Chunk/Manifest、Run事件、Catalog投影与Recording完成分别幂等恢复；外部副作用不纳入伪分布式事务 | exactly-once、PLC与本地存储原子事务、具体事务/存储实现 |

## 3. 批准条件

- `FD-DM16-DM6`与`FD-WF051-DM6`必须指向相同七类Registry；
- Workflow、Project和Protocol候选必须投影相同ExternalEffect、unknown与EvidenceGap语义；
- Human批准前不得把本草稿Outcome改为APPROVED。

## 4. 人类批准声明

```text
待Human Architecture Owner在最终一次性批准指令中逐项确认；本草稿不构成批准。
```
