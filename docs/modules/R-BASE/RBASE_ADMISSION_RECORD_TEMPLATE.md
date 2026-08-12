# R-BASE Admission Record 模板

> 每项新增或扩展的R-BASE能力、依赖、后台设施、第三方库、公共头导出或进程级状态必须复制本模板形成独立记录。空字段、`TBD`或无证据链接均视为`NOT_VERIFIED`，不得合并。

## 1. 身份与范围

| 字段 | 值 |
|---|---|
| Admission ID | `RB-ADMISSION-<NNN>` |
| 状态 | `DRAFT / REVIEW / ACCEPTED / REJECTED / SUPERSEDED` |
| 审计提交 | `<immutable commit>` |
| 候选API/依赖/设施 | `<exact symbols, targets, headers and purpose>` |
| 写集 | `<paths>` |
| supersedes / related rejection | `<IDs or none>` |
| 提案fingerprint | `<normalized purpose + API/dependency/resource digest>` |
| Architecture Report | `<path + SHA-256>` |

## 2. RB-ADM逐项证据

| Rule | 结论 | 必需内容 | 证据引用 |
|---|---|---|---|
| `RB-ADM-01` | `PASS/FAIL/NOT_VERIFIED` | 消费模块A与不同用例；消费模块B与不同用例；共享的是语义而非代码形状 | `<links/hashes>` |
| `RB-ADM-02` | `PASS/FAIL/NOT_VERIFIED` | include/import/link/type-source清单；业务DTO/Schema扫描 | `<links/hashes>` |
| `RB-ADM-03` | `PASS/FAIL/NOT_VERIFIED` | Windows/Linux测试向量、工具链与结果 | `<links/hashes>` |
| `RB-ADM-04` | `PASS/FAIL/NOT_VERIFIED` | 失败/取消/Deadline；分配、锁、线程、队列、I/O与关闭预算 | `<links/hashes>` |
| `RB-ADM-05` | `PASS/FAIL/NOT_VERIFIED` | ABI/IDL/公共头和第三方类型泄漏分析 | `<links/hashes>` |
| `RB-ADM-06` | `PASS/FAIL/NOT_VERIFIED` | 消费模块局部、相邻窄Owner、R-BASE三种归属比较 | `<links/hashes>` |

任一项不是PASS，Decision必须是REJECTED或继续保持DRAFT/REVIEW。

## 3. 依赖与资源清单

```yaml
public_headers: []
public_type_origins: []
private_dependencies: []
target_links: []
generated_schema_or_dto: []
mutable_globals: []
singletons_or_service_locators: []
threads: []
queues: []
filesystem_network_ipc: []
telemetry_or_crash_backends: []
allocations_locks_and_shutdown: []
```

“无”必须写空数组；不能删除字段。

## 4. 负向Conformance

| ID | Fixture observed | Test verdict | Evidence |
|---|---|---|---|
| `RB-ARC-01` | `BLOCK/NOT_RUN` | `PASS/BLOCK/NOT_VERIFIED` | `<public type source>` |
| `RB-ARC-02` | `BLOCK/NOT_RUN` | `PASS/BLOCK/NOT_VERIFIED` | `<helper/alias/macro fixture>` |
| `RB-ARC-03` | `BLOCK/NOT_RUN` | `PASS/BLOCK/NOT_VERIFIED` | `<business DTO/schema fixture>` |
| `RB-ARC-04` | `BLOCK/NOT_RUN` | `PASS/BLOCK/NOT_VERIFIED` | `<global/singleton fixture>` |
| `RB-ARC-05` | `BLOCK/NOT_RUN` | `PASS/BLOCK/NOT_VERIFIED` | `<backend/thread/queue fixture>` |
| `RB-ARC-06` | `BLOCK/NOT_RUN` | `PASS/BLOCK/NOT_VERIFIED` | `<dependency allowlist fixture>` |
| `RB-ARC-07` | `BLOCK/NOT_RUN` | `PASS/BLOCK/NOT_VERIFIED` | `<rejected proposal fingerprint check>` |
| `RB-ARC-08` | `BLOCK/NOT_RUN` | `PASS/BLOCK/NOT_VERIFIED` | `<record schema check>` |

负向Fixture只有在`observed=BLOCK`且证据与预期违规相符时，`test verdict`才可以为PASS；`observed=BLOCK`表示被测违规候选遭拒，`test=PASS`表示检查器正确识别了它，两者不得混用。

## 5. Owner与审查

| 角色 | 身份/记录 | 结论 | UTC时间 | 证据/签名引用 |
|---|---|---|---|---|
| Proposer/Builder |  | submitted |  |  |
| R-BASE Owner |  | `ACCEPT/REJECT`建议 |  |  |
| Adjacent Semantic Owner |  | `NO_CONFLICT/MORE_NARROW_OWNER/CONFLICT` |  |  |
| Independent Architecture Reviewer |  | `PASS/BLOCK` |  |  |
| Human Architecture Owner |  | `APPROVED/REJECTED` |  |  |

AI不得填写Human Architecture Owner的APPROVED。Reviewer PASS不是架构批准。

## 6. 最终Decision

```yaml
decision: DRAFT | ACCEPTED | REJECTED | SUPERSEDED
effective_commit: null
reason: ""
conditions: []
rejection_owner_location: ""
evidence_manifest: ""
```

REJECTED记录必须保留；重提时引用它并说明实质变化。只有完整PASS、Human批准且Evidence Manifest绑定审计提交后，才能标为ACCEPTED。

发布位置：`docs/modules/R-BASE/admissions/RB-ADMISSION-<NNN>.md`。Integrator同步机器可读索引；记录发布后追加保持不变，纠正或重审以新Admission ID和`supersedes`完成。
