# DR-PROJECT-GATEA-001 — C-PROJECT Gate A最小范围

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PROJECT-GATEA-001` |
| Status | **APPROVED** |
| Decision scope | PRJ-001～PRJ-032及`contracts/project-schema/**`的Gate A机器投影 |
| Human Approver / role / time | zqfly / QiVision Architecture Owner / 2026-08-12T16:49:47Z |
| Effective version | `qivision.project.gatea/0.1` |

## 1. 批准的不可变输入

| 输入 | Commit / SHA-256 |
|---|---|
| Candidate commit | `782284a2c7eadea5e3d0a177750276304b0e969c` |
| Project/Recipe候选正文 | `300e8356001c23179d080ada3526ae249ad117b675239e66e80afff4ec01b166` |
| Project组Manifest | `755d72bd4b4cef71f2159ae6322b323314459098b88cd4a98c67c7ee00ccb18c`；[完整清单](../../gates/preparation/GATE_A_CANDIDATE_HASHES.md) |
| Conformance vectors | `de3706dded48eaf1c3371afc3789973f4856211a3aaa71748aeae6bfa75b1881` |
| Review Report | [WI-GATEA-CLOSURE-001 §12](../../work-items/WI-GATEA-CLOSURE-001_Remaining_Contracts_and_Entry_Evidence.md#12-独立审查round-2最终结论)；C-PROJECT Gate A PASS，RV-GAC-001～006 CLOSED |

## 2. 批准Outcome

**APPROVED**：批准稳定身份、不可变Revision、显式依赖闭包、Run Snapshot、资源ArtifactRef绑定、Capability校验、同Major副本迁移、未知必需语义/绝对路径拒绝和Policy引用位置。

明确不批准归档容器、签名/证书算法、数据库、秘密、UI Workspace、跨Major迁移或OD-1生产自动删除；不等于Project/Recipe Contract v1.0。

## 3. 人类批准声明

```text
批准人zqfly以QiVision Architecture Owner身份批准C-PROJECT Gate A最小范围，绑定本记录§1的commit、正文、组Manifest与Conformance向量哈希。
```
