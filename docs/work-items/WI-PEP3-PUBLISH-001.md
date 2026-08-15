# WI-PEP3-PUBLISH-001 — PEP3-C4 F-PUBLISH 原子发布

| 项目 | 内容 |
|---|---|
| 状态 | **Builder 完成；待独立 Reviewer** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `codex/pep3-package-001@6fd6a75e2a4408fac39611cb25be2f4b5a93a8a1`；其父 `main@64470dd0f7821c6b552f220e77738ef5cecda639` 已含 PEP3-A/B/C2 |
| 批准依据 | [DR-PEP-005](../../decisions/DR-PEP-005.md) 的 `PEP3-PUB`；直接消费 PEP3-C3 的 verified Distribution 读取面 |

## 1. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Publish/**
  - pep-dotnet/tests/QiVision.Pep.Publish.Conformance/**
  - docs/work-items/WI-PEP3-PUBLISH-001.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Package/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - pep-dotnet/testing/QiVision.Pep.Testing/**
  - decisions/DR-PEP-005.md
  - docs/pep/**
protected:
  - QiVisionPlatform.sln
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - decisions/**
```

## 2. 交付边界

`CandidatePublisher` 只拥有独立 PublishOperation，不参与 Derivation 编排，也不触发构建。它以 `(candidate_id, release_key, idempotency_key)` 显式启动或恢复发布：读取 sealed Candidate 精确字节，以 F-PACKAGE verified reader 重算正式 Manifest/payload/Candidate 身份，再读取并验证同一 Build Record 已 finalized+succeeded、record hash 与 Candidate 五项绑定完全一致；任一失败均发生在 release binding 可见前。

发布状态严格为 `initializing → validating → committing → succeeded|failed`。Release binding 只在当前 writer token+epoch fence 下提交；普通获取不得抢过期 writer，恢复路径只通过显式 expired-writer takeover。正式 `published_utc` 与 `binding_version` 只来自 Release Repository，Receipt 只由 binding 确定性投影。

本卡不修改 Candidate 为“published”状态，不把 Distribution 复制到第二套 Store；发布可见性就是不可覆写 `release_key → exact Candidate/Distribution/Publication` binding。查询和 binding 后恢复不依赖 writer lease。

## 3. 崩溃、幂等与 outbox 不变量

1. idempotency entry 先分配 Publish Operation；同 key+digest 恢复同一 Operation/Publication，同 key 异 digest 明确冲突；
2. Publication ID 是 `(publish_operation_id, request_digest)` 的确定性身份，因此 idempotency entry 已写、Operation 尚未建立的窗口可以重建，不会生成第二 Publication；
3. binding 前失败持久化 failed Operation 与机器错误；binding 一旦可见，任何后续异常或记账窗口只允许从 binding 重建同一 Receipt 并推进 succeeded；
4. 每次状态 CAS 与 publish outbox 在同一 Store 原子提交；重放先 append-if-absent 再 ack，append 后 ack 前崩溃不会丢事件或复制事件；
5. 活动 writer 不可被抢；过期 writer 只通过 observation epoch + 显式 takeover；旧 fence 的零写入由 PEP3-B Store Conformance 负责，本卡验证业务恢复会消费该语义；
6. release key 已绑定另一个 Candidate 或 Publication 时，本 Operation 失败且不改写原 binding；即使 Distribution ID 相同也不得按内容等价替代精确 Candidate；
7. caller cancellation 只终止当前调用，不把持久 PublishOperation 猜成 failed；下次同 idempotency key 恢复。

## 4. Error Registry additive 提案

本卡未修改冻结 Registry。持久 `OperationEvent.error.code` 只使用 Registry 已有的 `PEP.IDEMPOTENCY.CONFLICT`、`PEP.PUBLICATION.RELEASE_KEY_CONFLICT`、`PEP.INTEGRITY.DIGEST_MISMATCH` 或 `PEP.OPERATION.INVALID_TRANSITION`；模块细分原因放在 `rule_id`，因此不会把未登记码写入公共事件流。PEP3-D/Application 若要把下列细分结果提升为公共 API error code，应按 additive 流程登记：

| Code | Category | Owner | Retryability |
|---|---|---|---|
| `PEP.PUBLISH.INVALID_REQUEST` | validation | F-PUBLISH | never |
| `PEP.PUBLISH.IDEMPOTENCY_CONFLICT` | conflict | F-PUBLISH | new_operation |
| `PEP.PUBLISH.CANDIDATE_UNAVAILABLE` | not_found | F-PUBLISH | after_external_change |
| `PEP.PUBLISH.CANDIDATE_INTEGRITY` | integrity | F-PUBLISH | after_external_change |
| `PEP.PUBLISH.RECORD_NOT_SUCCEEDED` | conflict | F-PUBLISH | after_external_change |
| `PEP.PUBLISH.RECORD_MISMATCH` | integrity | F-PUBLISH | after_external_change |
| `PEP.PUBLISH.RELEASE_CONFLICT` | conflict | F-PUBLISH | new_operation |
| `PEP.PUBLISH.WRITER_UNAVAILABLE` | concurrency | F-PUBLISH | same_request |
| `PEP.PUBLISH.STORE_CONFLICT` | concurrency | F-PUBLISH | same_request |

## 5. Builder 验证

- F-PUBLISH Release：0 warning / 0 error；
- Publish Conformance：12/12 PASS，连续重复 10 轮全通过；
- 全仓既有回归与 C3/C4 合计：144/144 PASS（PEP-0 51、Storage 14、Catalog 10、Validator 7、Resolver 8、Materializer 9、Provenance 8、PEP-1 3、PEP-2 2、F-CONFORMANCE 9、F-PACKAGE 11、F-PUBLISH 12）；
- 覆盖 sealed+succeeded 双门、同请求串行与并发幂等收敛、异请求冲突、Record/Candidate 漂移、Distribution 篡改、binding 后崩溃恢复、failed 状态与幂等完成之间的恢复窗口、活动 writer 不抢/过期显式接管、release key 不改绑、outbox append/ack 窗口与非法 key 零持久状态；
- 根 solution、公共 DTO/Port、Schema/向量、Golden、Error Registry、F-PIPELINE 与 Forge API 零修改；
- 本卡不自宣 Reviewer PASS，不解锁 PEP3-D/E 或 PEP-4。

## 6. 非目标

- 不实现 F-PIPELINE、Forge Application API、Workbench、自动发布、真实签名或 License；
- 不选择长期发布库存储、分布式共识、保留/删除策略或 SLA；
- 不把事件转发失败解释为发布失败；outbox 保留待重放；
- 不让 F-PUBLISH 依赖 Build Executor、F-CONFORMANCE Provider 或 Runtime/Studio。
