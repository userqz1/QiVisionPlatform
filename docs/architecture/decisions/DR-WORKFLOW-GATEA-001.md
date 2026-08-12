# DR-WORKFLOW-GATEA-001 — C-WORKFLOW Gate A最小范围

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-WORKFLOW-GATEA-001` |
| Status | **APPROVED** |
| Decision scope | WF-001～WF-091及`contracts/workflow/**`的Gate A机器投影 |
| Human Approver / role / time | zqfly / QiVision Architecture Owner / 2026-08-12T16:49:47Z |
| Effective version | `qivision.workflow.gatea/0.1` |

## 1. 批准的不可变输入

| 输入 | Commit / SHA-256 |
|---|---|
| Candidate commit | `782284a2c7eadea5e3d0a177750276304b0e969c` |
| Workflow候选正文 | `a7a94c427e45716dae97e48d62830b88b23b47c22d0d8159aa0eec57bd63c63a` |
| Workflow组Manifest | `46ba2442444bf4abb360e6c1bfab316aa1bb22d66c8cadf584b931f094bda7b1`；[完整清单](../../gates/preparation/GATE_A_CANDIDATE_HASHES.md) |
| Conformance vectors | `701fa60ad86082e1dadc306f7a1540f826e55fa906a0bebdf9c5d083c5d9b00b` |
| Review Report | [WI-GATEA-CLOSURE-001 §12](../../work-items/WI-GATEA-CLOSURE-001_Remaining_Contracts_and_Entry_Evidence.md#12-独立审查round-2最终结论)；C-WORKFLOW Gate A PASS，RV-GAC-001～006 CLOSED |

## 2. 批准Outcome

**APPROVED**：批准Source/Process/Sink、端口与Inspection DAG、Run/Node事实、取消/Deadline/重试、ExecutionInputSet、七类Profile、DataPublicationPort、ExternalEffect/EvidenceGap及状态竞争表。

明确不批准调度/线程/队列实现、容量/时长数值、Plugin ABI、RunRecord物理格式、Transport或完整Job Orchestration；不等于Workflow Contract v1.0。

## 3. 人类批准声明

```text
批准人zqfly以QiVision Architecture Owner身份批准C-WORKFLOW Gate A最小范围，绑定本记录§1的commit、正文、组Manifest与Conformance向量哈希。
```
