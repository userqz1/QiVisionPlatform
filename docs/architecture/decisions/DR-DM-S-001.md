# DR-DM-S-001 — Artifact、Catalog、Retention与Replay边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-DM-S-001` |
| Status | **APPROVED** |
| Decision scope | `DM-7`、`DM-8`、`DM-11`、`DM-12`、`DM-13` |
| Human Approver | zqfly |
| Approver role | QiVision Architecture Owner |
| Decided at | 2026-08-12T16:49:47Z |
| Effective contract/version | DM-S Gate A snapshot / `qivision.data-management.gatea/0.1` |
| Supersedes | None |

## 1. 批准的不可变输入

| 字段 | 值 |
|---|---|
| Source document | `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` |
| Candidate commit | `782284a2c7eadea5e3d0a177750276304b0e969c` |
| Source SHA-256 | `704ac319aa469497e29423c15912efe939070979244bbad19367436d9bb7a8f4` |
| Hash manifest | [Gate A候选哈希清单](../../gates/preparation/GATE_A_CANDIDATE_HASHES.md) |
| Reviewed decisions | DM-7、DM-8、DM-11、DM-12、DM-13 |
| Review Report | [WI-GATEA-CLOSURE-001 §12](../../work-items/WI-GATEA-CLOSURE-001_Remaining_Contracts_and_Entry_Evidence.md#12-独立审查round-2最终结论)；原独立Reviewer Round 2：PASS，RV-GAC-001～006 CLOSED |

## 2. 逐项批准决定

| Decision | Outcome | 候选批准值 | 明确排除 |
|---|---|---|---|
| DM-7 | APPROVED | 大载荷进入Artifact；RunRecord/Catalog只存摘要和引用；not-retained/缺失显式 | ArtifactRef物理编码、数据库Schema |
| DM-8 | APPROVED | Artifact/Manifest不可变；语义身份与content hash分离；Manifest原子发布后引用才有效 | 哈希算法、目录/对象存储、分块/压缩布局 |
| DM-11 | APPROVED | Catalog是可重建、幂等的元数据投影，不是热路径或载荷权威 | 查询数据库与索引产品 |
| DM-12 | APPROVED | Retention Class、水位、Tombstone及不可达才删除；OD-1前仅dry-run/隔离测试清理 | OD-1算法、生产自动物理删除、保留数值 |
| DM-13 | APPROVED | Data Replay/Execution Reproduction分级；新身份/时钟域；ReplayOrigin与ReplayClockMapping；缺失和时间不连续显式 | Recording Format、结果逐位相同承诺、外部现场状态复现 |

## 3. 生效条件与排除

- OD-1继续开放，批准DM-12不得被解释为生产删除算法已选；
- Project/Protocol候选只引用Artifact/Replay语义，不复制成第二权威；
- 本记录不批准OD-1或生产Artifact自动物理删除，也不批准Plugin ABI、Recording Format、Buffer ABI、具体Transport/Codec、安全算法、GPU后端、容量、Deadline或性能数值，不单独授权A-2xx生产实现。

## 4. 人类批准声明

```text
批准人zqfly以QiVision Architecture Owner身份批准DM-7、DM-8、DM-11、DM-12、DM-13；批准输入为commit 782284a2c7eadea5e3d0a177750276304b0e969c，源文档SHA-256为704ac319aa469497e29423c15912efe939070979244bbad19367436d9bb7a8f4；OD-1继续开放。
```
