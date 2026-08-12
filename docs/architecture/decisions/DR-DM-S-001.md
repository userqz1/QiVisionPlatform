# DR-DM-S-001 — Artifact、Catalog、Retention与Replay边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-DM-S-001` |
| Status | **DRAFT · NOT APPROVED** |
| Decision scope | `DM-7`、`DM-8`、`DM-11`、`DM-12`、`DM-13` |
| Human Approver | — |
| Approver role | — |
| Decided at | — |
| Effective contract/version | 待批准后形成DM-S Gate A快照 |
| Supersedes | None |

## 1. 待绑定的不可变输入

| 字段 | 值 |
|---|---|
| Source document | `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` |
| Candidate commit | `75c44413be3d6cf2a2608cdd43b45cee37a10d78` |
| Source SHA-256 | `131bd41dc3e8b46a9b2220c5680e2349da1ca0bee2b33740fd2767a86faff5b6` |
| Hash manifest | [Gate A候选哈希清单](../../gates/preparation/GATE_A_CANDIDATE_HASHES.md) |
| Reviewed decisions | DM-7、DM-8、DM-11、DM-12、DM-13 |
| Review Report | **待独立Sol XHigh Reviewer；必须审候选commit，不得审本草稿的后续批准元信息** |

## 2. 逐项候选决定

| Decision | Outcome | 候选批准值 | 明确排除 |
|---|---|---|---|
| DM-7 | DRAFT | 大载荷进入Artifact；RunRecord/Catalog只存摘要和引用；not-retained/缺失显式 | ArtifactRef物理编码、数据库Schema |
| DM-8 | DRAFT | Artifact/Manifest不可变；语义身份与content hash分离；Manifest原子发布后引用才有效 | 哈希算法、目录/对象存储、分块/压缩布局 |
| DM-11 | DRAFT | Catalog是可重建、幂等的元数据投影，不是热路径或载荷权威 | 查询数据库与索引产品 |
| DM-12 | DRAFT | Retention Class、水位、Tombstone及不可达才删除；OD-1前仅dry-run/隔离测试清理 | OD-1算法、生产自动物理删除、保留数值 |
| DM-13 | DRAFT | Data Replay/Execution Reproduction分级；新身份/时钟域；ReplayOrigin与ReplayClockMapping；缺失和时间不连续显式 | Recording Format、结果逐位相同承诺、外部现场状态复现 |

## 3. 批准条件

- OD-1继续开放，批准DM-12不得被解释为生产删除算法已选；
- Project/Protocol候选只引用Artifact/Replay语义，不复制成第二权威；
- Human批准前不得把本草稿Outcome改为APPROVED。

## 4. 人类批准声明

```text
待Human Architecture Owner在最终一次性批准指令中逐项确认；本草稿不构成批准。
```
