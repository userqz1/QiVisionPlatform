# WI-PEP3-D-SUCCESS-COMMIT-001 — Derivation 成功提交与取消线性化收口候选

| 项目 | 内容 |
|---|---|
| 状态 | **Human Architecture Owner 已批准；Contract Editor 实施完成，待独立有限复审** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@4f30864a594c02f5c85587dffda7dc07188e0609` |
| 性质 | PEP3-D 实现中发现的最小公共面修订；本卡不实现 F-PIPELINE |
| write_set | 本文件；`decisions/DR-PEP-007.md`；批准后才允许修改 Operation DTO/Store/Conformance |
| protected | 身份投影、Manifest Schema、Golden、Candidate/Release/Publish、F-PUBLISH、PEP3-E |

## 1. 可复现的阻塞竞态

当前成功顺序是：`Seal Candidate → FinalizeSucceeded Record → Operation succeeded`，而
`RequestCancellationAsync` 对任意 `running` stage 都可写 `cancel_requested`。因此存在：

1. Candidate 已 sealed，Operation 为 `running/finalize_record`；
2. Coordinator 定稿 succeeded Record；
3. 并发取消先把 Operation CAS 为 `cancel_requested`；
4. Coordinator 的 succeeded CAS 失败；
5. Build Record 已不可变为 succeeded，状态机又正确禁止 `cancel_requested → succeeded`；
6. Operation 无法匹配 Record，也不能合法改写为 canceled/failed，形成永久死结。

单纯重试、放开 `cancel_requested → succeeded`、或在 Record 后补写取消都会破坏已批准语义。
根因是“成功提交已经不可逆”的线性化点没有进入 OperationStore 的原子竞争域。

## 2. 候选决定

### 2.1 成功提交线性化点

`running/<任意早期 stage> → running/finalize_record` 的 owner-fenced CAS 是 Derivation
成功提交意图的唯一线性化点。只有满足以下前置的 F-PIPELINE 才能发起：

1. Package 与全部 required Conformance 已 PASS；
2. Candidate 已 sealed，身份与摘要已验证；
3. Candidate 不可变引用已经 append-once 写入 Build Record 草稿；
4. CAS 携带当前未过期 owner fence，并与进度 outbox 原子提交。

`finalize_record` 在第一阶段专用于该成功提交窗口。失败、取消、process_lost 从其实际 stage
定稿，不借用 `finalize_record` 伪装成功进度。

### 2.2 取消与成功提交谁先落盘谁获胜

`DerivationCancelRequestOutcome` additive 增加 `SuccessCommitStarted`：

- 若取消先在 Store 临界区落盘，Operation 变为 `cancel_requested`；随后进入
  `finalize_record` 的 owner CAS 必须失败且零写入，Coordinator 走 canceled 收口；
- 若 owner-fenced `finalize_record` CAS 先落盘，后续取消返回
  `SuccessCommitStarted + 当前快照`，且状态、version、sequence、outbox **零写入**；
- `requestedUtc` 仍只用于成功接受的取消审计；该结果不生成取消事件；
- 不增加 `cancel_requested → succeeded`，不把未定稿 Record 冒充成功。

这不是“忽略取消”：在 Candidate sealed 且引用已持久化后，成功提交已进入不可逆本地提交窗口，
取消必须在线性化点之前获胜。API/Workbench 应把 `SuccessCommitStarted` 显示为“提交已开始，等待终态”，
不得显示 canceled。

### 2.3 崩溃恢复保持原规则

- `running/finalize_record + finalized succeeded Record`：恢复器验证 sealed Candidate 后，只能补齐
  Operation succeeded；
- `running/finalize_record + draft Record`：说明在提交意图后、Record 定稿前崩溃；第一阶段仍按
  DR-PEP-005 隔离 Candidate/staging，并以 `failed/process_lost` 收口；
- lease 超时本身不证明执行器死亡；DR-PEP-004 attested takeover 规则不变；
- PublishOperation、Release binding 与 F-PUBLISH 完全不变。

## 3. 最小代码修改面

Human Approval 后由单一 Contract Editor：

1. `DerivationCancelRequestOutcome` additive 增加 `SuccessCommitStarted`；
2. 内存与文件 `IOperationStore.RequestCancellationAsync` 在同一原子临界区内，对
   `running/finalize_record` 返回该结果且零写入；
3. Application Contract §5.2/§9 定位 `finalize_record` 为成功提交线性化点；
4. F-PIPELINE 仅在 §2.1 四项前置全部满足后推进该 stage，推进后不再请求/接受用户取消，
   而是定稿 succeeded Record 并收口 Operation；
5. Error Registry 无需新增条目，该结果是可观察状态而非错误。

## 4. 必需 Conformance

1. 取消与进入 `finalize_record` 并发，受同一 Store 锁串行化且恰一方获胜；
2. 取消先赢：stage CAS 失败且零 outbox，最终可定稿 canceled Record；
3. 成功提交先赢：取消返回 `SuccessCommitStarted`，Operation version/sequence/outbox 逐字节不变；
4. succeeded Record 定稿后、Operation succeeded 前注入崩溃，恢复为同一 succeeded 终态；
5. `finalize_record` 后、Record 定稿前注入崩溃，Candidate 被 quarantine，Record/Operation 以
   `failed/process_lost` 收口；
6. 没有 sealed Candidate 或 Candidate fact 时，Coordinator 不得推进 `finalize_record`；
7. 既有 `cancel_requested → succeeded` 负向测试继续 PASS。

## 5. 不批准

- 不放开 `cancel_requested → succeeded`；
- 不增加新的终态或改写 Build Record；
- 不让取消依赖 wall-clock/lease timeout；
- 不修改 Candidate、Package、Publish、Release、身份投影、Manifest 或 Golden；
- 不批准 PEP3-E、Workbench 行为实现或 PublishOperation 后台扫描。

## 6. Contract Editor 实施记录

- 批准输入：`20b47352543af449e93f82eb157141a66bf0092c`；批准记录见 `DR-PEP-007`。
- `DerivationCancelRequestOutcome` 仅 additive 增加 `SuccessCommitStarted`；Error Registry 零变更。
- 内存与文件 Store 都在既有原子临界区内对 `running/finalize_record` 返回当前快照，不写 state/version/sequence/outbox，不消费 `requestedUtc`。
- 新增内存确定性双顺序测试与文件 Store 双 Host 并发测试；同时保留 `cancel_requested → succeeded` 负向断言。
- Release 整体构建 `0 warning / 0 error`；13 套件合计 `162/162 PASS`；`dotnet format --verify-no-changes` PASS；`git diff --check` PASS。
- 本卡未实现 F-PIPELINE；崩溃窗口、sealed Candidate/fact 前置和 canceled 后 quarantine 由恢复 F-PIPELINE 时按已批准语义落地并审查。
