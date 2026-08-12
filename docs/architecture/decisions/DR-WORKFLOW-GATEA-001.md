# DR-WORKFLOW-GATEA-001 — C-WORKFLOW Gate A最小范围

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-WORKFLOW-GATEA-001` |
| Status | **DRAFT · NOT APPROVED** |
| Decision scope | WF-001～WF-091及`contracts/workflow/**`的Gate A机器投影 |
| Human Approver / role / time | — / — / — |
| Effective version | 待批准：`qivision.workflow.gatea/0.1` |

## 1. 待绑定输入

| 输入 | Commit / SHA-256 |
|---|---|
| Candidate commit | `75c44413be3d6cf2a2608cdd43b45cee37a10d78` |
| Workflow候选正文 | `5367eb3d844222ff55d90558ef4f0295daa1469b5c3bf1711d3136d44877a577` |
| Workflow组Manifest | `a31d7b3e477b046a7715dd663677e0036a006f818c22471febf3655c9358302d`；[完整清单](../../gates/preparation/GATE_A_CANDIDATE_HASHES.md) |
| Conformance vectors | `ba6615a50ff77dee15e0ea5588238c95aa2ddc85187edd2462df52b2ae1c449f` |

## 2. 候选Outcome

**DRAFT**：拟批准Source/Process/Sink、端口与Inspection DAG、Run/Node事实、取消/Deadline/重试、ExecutionInputSet、七类Profile、DataPublicationPort、ExternalEffect/EvidenceGap及状态竞争表。

明确不批准调度/线程/队列实现、容量/时长数值、Plugin ABI、RunRecord物理格式、Transport或完整Job Orchestration；不等于Workflow Contract v1.0。

## 3. 人类批准声明

```text
待Human Contract Owner在最终一次性批准指令中确认；本草稿不构成批准。
```
