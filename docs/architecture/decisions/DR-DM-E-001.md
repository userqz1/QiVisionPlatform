# DR-DM-E-001 — 交付、执行事实与崩溃边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-DM-E-001` |
| Status | **APPROVED** |
| Decision scope | `DM-6`、`DM-9`、`DM-10`、`DM-15` |
| Human Approver | zqfly |
| Approver role | QiVision Architecture Owner |
| Decided at | 2026-08-12T16:49:47Z |
| Effective contract/version | DM-E Gate A snapshot / `qivision.data-management.gatea/0.1` |
| Supersedes | None |

## 1. 批准的不可变输入

| 字段 | 值 |
|---|---|
| Source document | `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` |
| Candidate commit | `782284a2c7eadea5e3d0a177750276304b0e969c` |
| Source SHA-256 | `704ac319aa469497e29423c15912efe939070979244bbad19367436d9bb7a8f4` |
| Hash manifest | [Gate A候选哈希清单](../../gates/preparation/GATE_A_CANDIDATE_HASHES.md) |
| Reviewed decisions | DM-6、DM-9、DM-10、DM-15 |
| Review Report | [WI-GATEA-CLOSURE-001 §12](../../work-items/WI-GATEA-CLOSURE-001_Remaining_Contracts_and_Entry_Evidence.md#12-独立审查round-2最终结论)；原独立Reviewer Round 2：PASS，RV-GAC-001～006 CLOSED |

## 2. 逐项批准决定

| Decision | Outcome | 候选批准值 | 明确排除 |
|---|---|---|---|
| DM-6 | APPROVED | 七类标准Profile Registry；有界Admission与Completion分离；多输入记录实际选择；ExternalEffect采用单调追加事实 | 队列容量、Deadline数值、调度/线程实现、Plugin确认实现 |
| DM-9 | APPROVED | Started先于Running可见；Run事件append/finalize、幂等、缺口可见；唯一终态；Amendment不覆盖历史 | 数据库/WAL产品、断电级默认承诺、RunRecord物理Schema |
| DM-10 | APPROVED | Required/Best-effort分离；Required accepted绑定容量承诺；完整性按逻辑项；EvidenceGap正式化 | Recording文件格式、压缩、容量数值、默认persist-before-actuate |
| DM-15 | APPROVED | Chunk/Manifest、Run事件、Catalog投影与Recording完成分别幂等恢复；外部副作用不纳入伪分布式事务 | exactly-once、PLC与本地存储原子事务、具体事务/存储实现 |

## 3. 生效条件与排除

- `FD-DM16-DM6`与`FD-WF051-DM6`必须指向相同七类Registry；
- Workflow、Project和Protocol候选必须投影相同ExternalEffect、unknown与EvidenceGap语义；
- 本记录不批准Plugin ABI、Recording Format、Buffer ABI、具体Transport/Codec、安全算法、GPU后端、容量、Deadline或性能数值，也不单独授权A-2xx生产实现。

## 4. 人类批准声明

```text
批准人zqfly以QiVision Architecture Owner身份批准DM-6、DM-9、DM-10、DM-15；批准输入为commit 782284a2c7eadea5e3d0a177750276304b0e969c，源文档SHA-256为704ac319aa469497e29423c15912efe939070979244bbad19367436d9bb7a8f4。
```
