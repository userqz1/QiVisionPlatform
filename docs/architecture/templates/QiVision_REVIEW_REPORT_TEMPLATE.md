# QiVision REVIEW REPORT Template

| 项目 | 内容 |
|---|---|
| Review ID | `RV-<WorkItem>-<NN>` |
| Work Item | `<WI-ID>` |
| Review round | `1 / 2 / orchestrator-authorized` |
| Previous report | `<none or prior Review ID>` |
| Reviewer | `<Agent/model/reasoning>` |
| Builder | `<independent identity>` |
| Reviewed revision | `<commit/diff hash>` |
| Contract snapshots | `<versions>` |
| Verdict | PASS / BLOCK / NOT_REVIEWABLE |

## 1. Reviewed Scope

- 已审文件/制品：
- 未审范围：
- 使用的构建/测试报告：

## 2. Findings

> 没有发现时明确写 `None`。每项必须有条款和可观察影响证据。纯格式、排版、链接展示、命名、Base64/编码形式、哈希清单或 Evidence 包装不得列为阻塞 Finding，除非已经造成内容损坏、必需机器制品不可解析、构建/测试中断、安全风险或批准源不可恢复。

### RV-001 — `<短标题>`

| 字段 | 内容 |
|---|---|
| Severity | P0 / P1 / P2 |
| Requirement | `<contract/acceptance ID>` |
| Evidence | `<file:line, test/log, observable behavior>` |
| Impact | `<correctness/compatibility/concurrency/memory/security/performance>` |
| Required correction | `<可判定修改>` |
| Regression test | `<必须新增或修改的测试>` |
| Prior finding/root-cause mapping | `<none or prior Finding ID + why same/different root cause>` |

复审必须沿用尚未解决的 Finding ID；确需拆分或合并时，保留到上一轮 ID 的根因映射。改标题、换 ID 或更换 Reviewer 不会把同一根因重置为第 1 轮。

## 3. Missing Evidence

- 未运行或无法验证的目标平台：
- 缺失日志/基准/旧样本：
- 缺失证据只影响它所支持的主张；该主张标为 `NOT_VERIFIED`。只有缺失内容是本 Work Item 明确必需且导致核心语义无法审查时，Verdict 才为 `NOT_REVIEWABLE` 或 `BLOCK`，不得连带阻塞无依赖范围。

## 4. Cross-cutting Assessment

| 维度 | 结论 | 证据/备注 |
|---|---|---|
| Contract conformance | PASS/BLOCK/N/A | |
| Module boundaries | PASS/BLOCK/N/A | |
| Error/cancel/timeout | PASS/BLOCK/N/A | |
| Memory/lifetime | PASS/BLOCK/N/A | |
| Data delivery/persistence/recovery | PASS/BLOCK/N/A | |
| Concurrency | PASS/BLOCK/N/A | |
| Compatibility | PASS/BLOCK/N/A | |
| Windows/Linux | PASS/BLOCK/N/A | |
| Performance/resources | PASS/BLOCK/N/A | |
| Security/supply chain | PASS/BLOCK/N/A | |

## 5. Unverified Assumptions

- `<assumption and why it remains unverified>`

## 6. Non-blocking Notes

- 仅记录不会影响本次 Gate 的改进建议；必要时转成后续 Work Item。

## 7. Final Review Verdict

> 此处只记录Reviewer结论，不构成人类契约/架构批准。需要批准时另建`QiVision_DECISION_RECORD_TEMPLATE.md`记录。

```text
Verdict:
Blocking finding IDs:
Required re-review scope:
Review round and prior report:
Escalation required: no | Orchestrator | Human Contract Owner/Architecture Owner
Reviewer confidence/evidence limitations:
```

若同一 Finding/根因在第 1 轮 `BLOCK` 后经一次修复，在第 2 轮仍为 `BLOCK`，此处必须标记升级；不得建议 Builder 自动开始第 3 次修复。
