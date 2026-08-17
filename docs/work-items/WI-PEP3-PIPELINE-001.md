# WI-PEP3-PIPELINE-001 — PEP3-D F-PIPELINE 可恢复派生编排

| 项目 | 内容 |
|---|---|
| 状态 | **Builder 完成；待独立 Reviewer** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@02695c8ff418545207d398d642f04f5826070764`（已含 PEP3-A/B/C1/C2/C3/C4 与 DR-PEP-006/007 实施） |
| 批准依据 | [DR-PEP-005](../../decisions/DR-PEP-005.md) `PEP3-PIPE`、[DR-PEP-006](../../decisions/DR-PEP-006.md)、[DR-PEP-007](../../decisions/DR-PEP-007.md) |

## 1. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Pipeline/**
  - pep-dotnet/tests/QiVision.Pep.Pipeline.Conformance/**
  - pep-dotnet/contracts/registries/error-registry.json  # additive one entry only
  - docs/work-items/WI-PEP3-PIPELINE-001.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Validator/**
  - pep-dotnet/src/QiVision.Pep.Resolver/**
  - pep-dotnet/src/QiVision.Pep.Materializer/**
  - pep-dotnet/src/QiVision.Pep.Conformance/**
  - pep-dotnet/src/QiVision.Pep.Package/**
  - pep-dotnet/src/QiVision.Pep.Provenance/**
  - pep-dotnet/src/QiVision.Pep.MockBuildExecutor/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - decisions/DR-PEP-005.md
  - decisions/DR-PEP-006.md
  - decisions/DR-PEP-007.md
protected:
  - QiVisionPlatform.sln
  - pep-dotnet/contracts/**  # Error Registry additive exception above
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - decisions/**
```

## 2. 模块与依赖边界

`DerivationCoordinator` 是唯一 Derivation Operation Coordinator，按
`validate → resolve → materialize → build → conformance → package → seal_candidate → finalize_record`
九阶段驱动已批准模块与 Port。Record 只经 F-PROVENANCE 读写；模块不直持
`IRecordStore`，不解析私有 Store 信封。Plan 先持久且复核可读后才进入下游；
Materializer 与 Build Executor 的真实字节全部进入 operation-scoped Staging；
F-PACKAGE 从该 Staging 重算正式身份链。

F-PIPELINE **不依赖 F-PUBLISH**，成功派生只得到 sealed Candidate 与 succeeded
Build Record；不自动创建 Release binding。本卡不实现第二套 Forge API，
PEP3-E 将使用本模块作为唯一派生应用核心。

## 3. 接受、幂等与取消

1. `StartDerivation` 用 `(operation_kind=derivation, idempotency_key, request_digest)`
   预分配唯一 Operation/Build Record；精确重试直接重放首次的 canonical accepted 响应，
   即使 Product Definition 之后变化也不改写已接受事实。
2. accepted 边界只在 Record 草稿、派生身份事实、Operation queued
   与对应 outbox 都已持久后返回；并发重放若在审计时间字节上竞争，
   必须验证已落盘事实的语义身份，不产生第二个 Operation。
3. `CancelDerivation` 的完整 Outcome + Versioned Operation snapshot 以 canonical JSON
   完成幂等记录；Operation 后续推进后重试仍返回首次结果，不重新解读当前状态。
4. 取消先赢时持久 `cancel_requested`，停止执行器后定稿 canceled Record，
   且 sealed Candidate 必须 quarantine；成功提交意图先赢时返回
   `SuccessCommitStarted` 且零取消写入，之后只能向 succeeded 收敛。
5. caller cancellation 只终止本次调用；不得把持久 Operation 猜为 failed/canceled。

## 4. owner、崩溃恢复与终态

1. 任一阶段状态 CAS 都携当前未过期 owner token+epoch fence，并与 outbox
   在 OperationStore 同一原子提交内更新；同 stage `Running → Running` 仅表达受 fence
   保护的进度事实。
2. 后台 Channel 只是有界唤醒提示；容量满时 `TrySignal=false` 不意味工作丢失。
   宿主启动必须用 `ListNonTerminalAsync` 扫描持久对象。
3. 过期 lease 不证明执行器死亡。`stage < build` 只可用
   `PreBuildNoExecutorAttestation`；`build` 及以后必须从 F-PROVENANCE 的严格恢复投影
   取回精确 `execution_id + process_identity`，经 Executor 确认退出后才能显式 takeover。
4. succeeded Record 已定稿而 Operation 未终态时，恢复只验证 Record hash、
   sealed Candidate 全身份与执行器退出证明，然后补写 succeeded Operation/outbox，
   不重写 Record。
5. sealed Candidate 已存在但 succeeded Record 未定稿的崩溃窗口不能猜测成功；
   确认旧执行器退出后必须 quarantine Candidate/Staging，并以 failed/process_lost
   Record + Operation + outbox 收口。
6. Operation 终态只在相同 outcome 的不可变 Build Record 定稿后才能发布；
   outbox 按 append-if-absent 写 EventStore 再 ack，重放不复制事件。

## 5. Error Registry additive 条目

| Code | Category | Owner | Retryability | 理由 |
|---|---|---|---|---|
| `PEP.DERIVATION.STAGE_FAILED` | `execution` | `F-PIPELINE` | `new_operation` | 某个派生阶段已持久失败并以 failed Record/Operation 收口；该 Operation 不可原地改写重跑 |

本卡对 `error-registry.json` 只新增上述一条，不改不删任何既有条目。特定失败原因保留在
`PepError.rule_id`；幂等、Definition revision、Resolver 无解、完整性与 process_lost
继续映射到 Registry 既有稳定码。

## 6. Builder 验证

- F-PIPELINE Release：0 warning / 0 error；
- Pipeline Conformance：7/7 PASS；
- 全部测试程序：169/169 PASS（Catalog 10、PEP-0 55、F-CONFORMANCE 9、
  F-MATERIALIZER 9、Mock Build Executor 8、F-PACKAGE 11、PEP-1 Integration 3、
  PEP-2 Integration 2、F-PIPELINE 7、F-PROVENANCE 10、F-PUBLISH 12、F-RESOLVER 8、
  Storage 18、F-VALIDATOR 7）；
- `dotnet format --verify-no-changes`：PASS；
- 纵向覆盖：真实模块成功链、Start/Cancel 幂等、Definition 变化后 accepted
  重放、取消先赢 + Candidate quarantine、成功提交先赢 + 原始 Outcome 重放、
  succeeded Record 后崩溃恢复、succeeded Record 前崩溃的 process_lost 隔离收口、
  有界后台提示与持久 Store 权威扫描。

## 7. 非目标与保留边界

- 不实现 PEP3-E `IForgeApplication` 组合根、Workbench 接线或第二套 API；
- 不自动发布，不依赖 F-PUBLISH，不扫描 PublishOperation；
- 不实现真实构建工具链、真实签名/密钥、License 服务、正式子产品或长期存储选型；
- Mock Build Executor 结果只在当前执行器实例内重放；宿主崩溃后不猜测构建成功，
  而是在精确进程退出证明后以 `process_lost` 保守收口；
- 本卡不自宣 Reviewer PASS，不解锁 PEP3-E/PEP-4。
