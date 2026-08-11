# QiVision DECISION RECORD Template

> 本模板只记录人类契约/架构批准。Reviewer PASS、Agent建议或文档中存在推荐值都不构成批准。

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-<scope>-<NN>` |
| Status | DRAFT / APPROVED / REJECTED / CONDITIONAL / SUPERSEDED |
| Decision scope | `<DC-x / DM-x / D8-A / ADR...，逐项列出>` |
| Human Approver | `<姓名或组织内可追溯身份>` |
| Approver role | `<Contract Owner / Architecture Owner / Product Owner>` |
| Decided at | `<UTC ISO-8601>` |
| Effective contract/version | `<例如 Data Contract v1.0>` |
| Supersedes / superseded by | `<DR-ID 或 None>` |

## 1. 被批准的不可变输入

| 字段 | 值 |
|---|---|
| Source document | `<仓库相对路径>` |
| Document version/status | `<版本与状态>` |
| Source SHA-256 or commit | `<精确哈希；本仓库无Git时必须用SHA-256>` |
| Immutable source snapshot | `<decisions/snapshots/<sha256>/<file>；有不可变Git commit/tag时可引用其一>` |
| Reviewed clause/decision IDs | `<逐项列出，不使用“全文默认批准”>` |
| Review Report references | `<RV-ID及路径>` |
| Evidence references | `<测试、基准、原型、外部依据的位置与哈希>` |

## 2. 逐项决定

| Decision ID | Outcome | Approved value / rejection reason | Conditions |
|---|---|---|---|
| `<DC-x>` | APPROVED / REJECTED / CONDITIONAL | `<精确结论>` | `<条件、到期或None>` |

没有列出的决策保持未批准。批次记录不得用一个总括结论替代逐项结果。

源哈希针对批准前候选快照。批准后在当前规格中把`☐`更新为Decision Record链接属于索引变化；除此之外，规范性正文、推荐值或批准范围一旦变化，受影响项必须重新进入候选状态并由新记录批准。

## 3. 依据与已知代价

- 选择依据：
- 被拒绝方案：
- 兼容性/迁移影响：
- 安全、性能或商业代价：
- 尚未解决但不阻塞本决定的事项：

## 4. 下游落地要求

| 目标规格/模块 | 必须落地的语义 | 验证入口 | 状态 |
|---|---|---|---|
| `<Workflow Contract>` | `<条款>` | `<Conformance/Gate>` | 待落地 |

## 5. 人类批准声明

```text
I approve/reject the decision items listed in §2 against the immutable input hash in §1.

Approver:
Role:
UTC timestamp:
Approval reference/signature method:
```

只有人类明确给出上述批准，且不可变源快照已保存并校验哈希后，`Status`才能从`DRAFT`改为对应终态。Agent不得代填签署身份或把Reviewer PASS转换为APPROVED。

## 6. 后续替代

本记录发布后不原地改写。纠正、撤销或改变条件时创建新的Decision Record，在双方`supersedes / superseded by`关系中建立链接。
