# WI-PEP3-D-RECOVERY-CONTRACT-001 — F-PIPELINE 可恢复编排公共面收口候选

| 项目 | 内容 |
|---|---|
| 状态 | **独立 Reviewer PASS；由 DR-PEP-006 批准；Contract Editor 实施完成，待有限复审** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@bcaa9ebf1b9bf99b4e31c7e8abcb70c258e4537c` |
| 性质 | PEP3-D 实现前置的最小公共面修订；本卡不实现 F-PIPELINE |

## 1. 写集

```yaml
write_set:
  - docs/work-items/WI-PEP3-D-RECOVERY-CONTRACT-001.md
  - decisions/DR-PEP-006.md
read_only:
  - decisions/DR-PEP-003.md
  - decisions/DR-PEP-004.md
  - decisions/DR-PEP-005.md
  - docs/pep/QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md
  - docs/pep/QiVision_Forge_引擎模块与接口_v0.1.md
  - pep-dotnet/**
protected:
  - pep-dotnet/**
  - QiVisionPlatform.sln
```

## 2. 机械复现的三个阻塞缺口

### RC-1：阶段无法持久化推进

`FileOperationStore.CompareExchangeWithOutboxAsync` 对每次 CAS 调用
`OperationStateMachine.CanTransition`。当前状态机不允许 `running → running`，所以
`queued → running/validate` 成功后，`validate → resolve → materialize → build → ...`
任何一次阶段推进都会返回 `false`。这与 DR-PEP-005 批准的九阶段 Coordinator 直接冲突。

### RC-2：后台处理器无法发现待恢复 Operation，也无法跨 Host 持久化取消请求

`IOperationStore` 只有按 ID 读取，没有稳定列举非终态 Operation 的入口；重启后的后台处理器
无法执行 DR-PEP-005 要求的“扫描持久对象恢复”。现有取消只能尝试 owner-fenced CAS；
API Host 若不是当前 owner，就不能把取消请求持久化。若改用进程内信号，Host 崩溃或多 Host
部署会丢失取消事实。

### RC-3：恢复器无法通过 F-PROVENANCE 读取草稿事实

`DerivationOperationSnapshot` 有 stage，但没有 Plan 引用、BuildExecutionHandle 或 Candidate 引用。
这些恢复事实必须进入 Build Record 草稿；然而 `BuildRecordProvenance` 只提供创建、追加与定稿，
没有只读恢复投影。让 F-PIPELINE 直接读取 `IRecordStore` 会违反 Application Contract §6 的
“RecordStore 归 F-PROVENANCE；Pipeline 不得直写/旁路”所有权边界，并形成第二套 Record 解析器。

## 3. 最小修订候选

### 3.1 允许同一运行状态内推进阶段

- `OperationStateMachine.CanTransition(Running, Running)` 返回 `true`；
- Store 继续强制 stage 单调不回退、Operation/Record/request identity 不变、
  `NextEventSequence` 恰加一、owner fence 有效以及状态+outbox 原子提交；
- 不允许任何终态自迁移或回退；本修订不允许 `Queued → Queued`，也不放宽
  `CancelRequested → Succeeded`。

这不是“原地重试 Operation”，而是同一 Operation 的可观察阶段进度。

### 3.2 增加恢复列举

在 `IOperationStore` 增加稳定分页的只读入口：

```csharp
ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListNonTerminalAsync(
    string? cursor,
    int pageSize,
    CancellationToken cancellationToken);
```

- 只返回非终态；按规范 Operation ID 稳定排序；游标为不透明继续点；
- 每个结果仍须经过与 `GetAsync` 相同的存储不变量校验；
- 列举不获取 owner、不续租、不触发接管；内存队列仍只作唤醒提示。

### 3.3 增加跨 Host、持久化且受限的取消请求原语

在 `IOperationStore` 增加：

```csharp
enum DerivationCancelRequestOutcome
{
    Requested,
    AlreadyRequested,
    OperationNotFound,
    AlreadyTerminal
}

record DerivationCancelRequestResult(
    DerivationCancelRequestOutcome Outcome,
    Versioned<DerivationOperationSnapshot>? Operation);

ValueTask<DerivationCancelRequestResult> RequestCancellationAsync(
    OperationId operationId,
    EventId eventId,
    DateTimeOffset requestedUtc,
    CancellationToken cancellationToken);
```

Store 必须在单一原子临界区内完成以下行为：

- 仅允许 `queued|running → cancel_requested`，保留当前 stage 与所有身份字段；
- 设置 `CancelRequested=true`，恰加一 event sequence，并把
  `operation.cancel_requested` 写入同一 durable outbox；
- 该原语不需要 owner fence，但权限严格限于“收紧为取消请求”，不得推进 stage、
  定稿 Record 或写入终态；
- 已是 `cancel_requested` 时幂等返回 `AlreadyRequested` 且零写入；终态返回
  `AlreadyTerminal` 且零写入；与 owner CAS 的竞争由 Store 锁和版本判定串行化；
- 取消请求不是 canceled。Coordinator 只有在执行器停止并成功定稿 canceled Record 后，
  才能用 owner-fenced CAS 写 `canceled`。

### 3.4 F-PROVENANCE 增加只读恢复投影

在 `BuildRecordProvenance` 增加只读 API（不修改 `IRecordStore`）：

```csharp
record RecoveredBuildRecordFact(
    string FactId,
    string RecordJsonPointer,
    ReadOnlyMemory<byte> CanonicalValueJson);

record BuildRecordRecoverySnapshot(
    BuildRecordId BuildRecordId,
    string RecordState,
    string? Outcome,
    IReadOnlyList<RecoveredBuildRecordFact> Facts,
    ReadOnlyMemory<byte> CanonicalRecordBytes);

ValueTask<BuildRecordRecoverySnapshot?> ReadRecoverySnapshotAsync(
    BuildRecordId buildRecordId,
    CancellationToken cancellationToken = default);
```

- 只能投影 Store 已持久化的字节，所有集合复制并按 Fact ID 稳定排序；
- draft 必须严格验证初始化事实与每个 fact envelope；finalized 必须验证终态 envelope、
  outcome 和冻结 `record_hash`；损坏时失败，不返回部分事实；
- 该 API 不提供追加、覆盖或删除，不产生第二权威；F-PIPELINE 仍不得直接依赖
  `IRecordStore`；
- F-PIPELINE 用它恢复精确 Plan 引用、`BuildExecutionHandle` 与 sealed Candidate 引用。

## 4. 必需 Conformance

1. `running/validate → running/resolve → ... → running/finalize_record` 可逐阶段 CAS，
   stage 回退、跳过身份约束或无 fence 仍失败且零 outbox；
2. 文件 Store 重启后分页列举所有非终态且不列终态，游标无重复/遗漏；
3. Cancel 与 owner 进度 CAS 并发时只有一个顺序成立，最终必为可恢复的
   `cancel_requested` 或已在取消前进入合法终态，不出现丢失请求；
4. 跨 Store 实例请求取消可见；重复取消零写入；终态取消零写入；
5. Provenance 重启后能逐字节恢复 Plan、ExecutionHandle、Candidate 事实；篡改 envelope、
   pointer、初始化身份或 finalized hash 必须拒绝；
6. 旧 owner、过期 owner 和未 attested takeover 的既有 DR-PEP-004 负向场景继续通过。

## 5. 实施与停止条件

- Human Approval 后由**单一 Contract Editor**一次修改 Domain 状态机、公共 Port/DTO、
  文件 Store、F-PROVENANCE 与对应 Conformance；
- 该修订独立合并并回归通过后，`codex/pep3-pipeline-001` 才继续生产实现；
- Error Registry 预计无需新增；若实现发现需要新码，只允许 additive 并交独立 Reviewer 裁定；
- 不改变身份投影、Schema/Golden、Candidate/Release/Publish 语义，不批准 PEP3-E、PEP-4、
  真实构建工具链、具体容量/租约时长或长期存储。

## 6. Contract Editor 实施结果

- `OperationStateMachine` 只增加带既有 Store stage 单调约束的
  `running → running`；同 stage 进度事件仍必须通过有效 owner fence，并与 outbox 原子提交；
- 内存与文件 `IOperationStore` 同步实现稳定非终态分页和受限取消原语；
  `requestedUtc` 仅写入审计事件，Store 的状态更新时间继续使用自身权威时钟；
- 取消与 owner 进度的并发测试不使用延时猜测，验证两个原子顺序都不会丢失取消；
- `BuildRecordProvenance` 只增加严格只读恢复投影；draft 与 finalized 损坏均失败关闭；
- 未增加 PublishOperation 后台扫描，未实现 F-PIPELINE，未修改 Error Registry、身份投影、
  Manifest Schema、Golden、Candidate、Release 或 Publish 语义。

本提交验证结果：Release 构建 `0 warning / 0 error`；PEP 全链
`160/160 PASS`（PEP-0 54、Storage 17、Provenance 10、Catalog 10、Validator 7、
Resolver 8、Materializer 9、PEP-1 Integration 3、PEP-2 Integration 2、
Conformance Engine 9、Mock Executor 8、Package 11、Publish 12）；
`dotnet format --verify-no-changes` PASS。上述结果是 Builder 证据，不替代独立 Reviewer Verdict。
