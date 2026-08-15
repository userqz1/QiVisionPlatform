# WI-PEP3-START-CLOSURE-001 — PEP-3 开工收口候选

| 项目 | 内容 |
|---|---|
| 状态 | **独立 Reviewer PASS；开工边界由 [DR-PEP-005](../../decisions/DR-PEP-005.md) 批准；PEP3-A、PEP3-B 与 PEP3-C2 均已独立 Reviewer PASS 并合入本地 main** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@6a5dd76c3511190a73fb4ad7fab72f30fe5c4476`；PEP-2 已完成，纵向文件存储闭环 99/99 PASS |
| 性质 | 只登记 PEP-3 必需公共缺口、批准边界和实施波次；不含生产代码，不批准 PEP-4/Workbench |

## 1. 写集

```yaml
write_set:
  - docs/work-items/README.md
  - docs/pep/README.md
  - docs/work-items/WI-PEP3-START-CLOSURE-001.md
  - decisions/DR-PEP-005.md
read_only:
  - docs/pep/**
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-002.md
  - decisions/DR-PEP-003.md
  - decisions/DR-PEP-004.md
  - pep-dotnet/**
protected:
  - pep-dotnet/src/**
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - pep-dotnet/testing/**
  - pep-dotnet/tests/**
  - QiVisionPlatform.sln
```

## 2. 为什么不能直接并行写五个模块

PEP-0～2 已冻结身份、Application DTO/Port、Plan、Candidate、Record、Operation/outbox 与文件 Store；但 PEP-3 首次真正消费打包、签名、发布和外部执行器边界。只读核对当前公共面后，有四个必须先由单一 Contract Editor 回答的缺口：

1. `BuildExecutionResult.Outputs` 只有 `ArtifactRef`，仓库没有受管的构建产物字节 Store；F-PACKAGE 无法根据引用读取、复算并打包真实字节；
2. `CandidateStore` 保存了 Distribution 字节，但 `GetAsync` 只返回 `CandidateSnapshot`；F-PUBLISH 与 `PreviewManifest` 无法读取已封存内容；
3. `ReleaseRepo` 只有获取 writer 和提交，没有续租、释放、epoch fencing 与崩溃后接管；当前内存替身取得一次 writer 后会永久占用；
4. Projection Registry 已登记 `pep.payload-manifest/v1`、`pep.distribution/v1`、`pep.distribution-manifest/v1`，但尚无对应机器 Schema/正负向量；示例仍是明确标注的 `v0-mock`，不能让 F-PACKAGE 把示例猜成正式编码。

这些不是格式问题。若不先收口，Build Executor、F-PACKAGE 与 F-PUBLISH 会各自建立私有路径、Manifest 或租约规则，纵向链路即使能跑也不能证明身份与恢复正确。

## 3. PEP3-A：公共契约最小修订候选

### 3.1 受管 staging 与构建输出

新增第一阶段内部 Port `IStagingArtifactStore`，它是 Forge 构建期临时制品的唯一字节权威，不是长期 Artifact 库，也不是客户 Distribution：

- 键至少包含 `operation_id + CanonicalRelativePath`；值包含 `ArtifactRef` 与不可变字节；
- `put-immutable`、`read-verified`、`list(operation_id)`、`quarantine(operation_id, reason)`；同键异字节必须冲突；读出必须复算摘要；
- 路径必须是规范相对路径，不得暴露绝对工作目录、反斜杠或 `..`；
- `BuildExecutionResult.Outputs` 改为携带规范相对路径的 `BuildOutputRef`，使 Pipeline 能把执行结果与 staging 字节一一对应；stdout/stderr 仍为 Artifact 引用；
- Mock Build Executor 只能执行仓库随附、固定协议的测试执行器，不接受 shell 命令字符串，不访问网络，不执行 Product Definition 中的任意命令；子进程使用 `UseShellExecute=false` 与参数列表，必须捕获进程树身份、exit code、stdout/stderr；
- staging 隔离只表示不可继续消费，不等于物理删除。自动清理由后续保留策略决定，本阶段不得静默删除恢复证据。

PEP3-A 应一次冻结以下最小公共形状；具体命名空间和文件拆分不属于批准语义：

```csharp
public sealed record BuildOutputRef(
    CanonicalRelativePath RelativePath,
    ArtifactRef Artifact);

public sealed record StagedArtifactContent(
    BuildOutputRef Reference,
    ReadOnlyMemory<byte> Bytes);

public interface IStagingArtifactStore
{
    ValueTask<bool> PutImmutableAsync(
        OperationId operationId,
        BuildOutputRef reference,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken);
    ValueTask<StagedArtifactContent?> ReadVerifiedAsync(
        OperationId operationId,
        CanonicalRelativePath relativePath,
        CancellationToken cancellationToken);
    ValueTask<IReadOnlyList<BuildOutputRef>> ListAsync(
        OperationId operationId,
        CancellationToken cancellationToken);
    ValueTask<bool> QuarantineAsync(
        OperationId operationId,
        string reasonCode,
        CancellationToken cancellationToken);
}
```

`BuildExecutionResult.Outputs` 从 `IReadOnlyList<ArtifactRef>` 窄改为 `IReadOnlyList<BuildOutputRef>`；其余字段不变。`PutImmutableAsync=false` 只能表示同键同字节的幂等重放；同键异字节、摘要不符、非法路径或 quarantined scope 必须产生可映射的结构化错误，不得都压成 `false`。

新增机器制品 `pep.build-execution-request/v1` 与正/负向量。请求绑定 `operation_id`、`build_record_id`、`plan_ref`、单一 target、staging scope 与固定 executor profile；不得携带任意 shell 文本或宿主绝对路径。

### 3.2 Candidate sealed content 读取

`ICandidateStore` additive 新增原子读取 `ReadSealedContentAsync(candidate_id)`，返回 `SealedCandidateContent`：

- 同一返回值包含 `CandidateSnapshot` 与 seal 时写入的**精确不可变 Distribution 字节**；
- 仅 `storage_state=sealed` 可返回；`quarantined`、缺失或损坏必须返回可判定失败，不得退化为只给 Snapshot；
- 文件实现必须在读取时拒绝 reparse/path escape，并验证载荷存在；F-PUBLISH 仍须使用 F-PACKAGE 机器 Schema 与冻结身份投影验证 Manifest、payload、Candidate/Record 交叉绑定，不能把“Store 能读”当成“内容可信”；
- 既有 `GetAsync` 保持只读元数据查询，不因本修订改变含义。

最小公共形状：

```csharp
public enum CandidateContentReadOutcome
{
    Available,
    NotFound,
    NotSealed,
    IntegrityFailure
}

public sealed record SealedCandidateContent(
    CandidateSnapshot Snapshot,
    ReadOnlyMemory<byte> DistributionBytes);

public sealed record CandidateContentReadResult(
    CandidateContentReadOutcome Outcome,
    SealedCandidateContent? Content);
```

`Available` 当且仅当 `Content != null`；其余 Outcome 必须 `Content == null`。该不变量在 DTO 构造入口强制并有负向 Conformance，避免非法组合进入 F-PUBLISH。

### 3.3 Release writer lease 与提交 fencing

Release writer lease 是**仓库写入互斥与 fence**，不是外部执行器存活证明；因此它与 Operation owner takeover 的证明边界不同，但必须满足以下原子规则：

1. `TryAcquireWriterAsync` 只能在无当前 writer 时成功；活动 writer 存在时失败；
2. 新增 renew/release 与显式 expired-takeover，全部返回结构化结果；writer epoch 单调递增且 clean release 后也不复用；
3. expired-takeover 只能在 ReleaseRepo 的同一跨进程锁临界区内，以 Store 权威时钟确认过期并生成新 token/epoch；它不声明旧进程死亡，因为旧 writer 的任何提交还必须经过第 4 条 fence；
4. `CommitBindingAsync` 必须在同一原子临界区验证当前 `token + epoch` 且租约未过期，再执行不可覆写 binding；旧、过期或不匹配 fence 必须失败且零写入；
5. writer 状态与 `last_epoch` 持久化；进程重启后不得回到 epoch 1；查询和 Receipt 重建不需要 writer lease；
6. 同发布键同一 Candidate 的重试返回原 binding；任一身份字段不同都必须冲突且原 binding 不变。

最小 Port 变化为：保留 `TryAcquireWriterAsync`，additive 新增 `GetWriterAsync / TryTakeoverExpiredWriterAsync(expected_epoch, new_owner) / RenewWriterAsync / ReleaseWriterAsync`；`CommitBindingAsync` 的授权参数由完整 `OwnerLease` 收窄为 `OwnerFence`。renew/release 使用独立 `ReleaseWriterLeaseChangeResult`，至少能区分 `succeeded/no_writer/fence_mismatch/lease_expired`，不得复用带有 `OperationNotFound` 的 Operation 专用结果枚举。

对应共享 Conformance 至少覆盖：活动 writer 不可抢；过期双 Host 竞争恰一成功；旧 fence renew/release/commit 全失败且零写；重启后 epoch 不复用；binding 已提交后重建逐字段相同 Receipt。

### 3.4 打包、签名与 Conformance 机器面

PEP3-A additive 新增并冻结以下机器制品，均须有正/负向量并由 PEP-0 CanonicalJson/身份投影执行：

| 制品 | 最小约束 |
|---|---|
| `pep.payload-manifest/v1` | 规范相对路径、media/type、真实 size 与 SHA-256；路径唯一；Windows 目标大小写折叠碰撞拒绝；不得包含 Manifest 自身或签名 |
| `pep.distribution-manifest/v1` | 最小非敏感身份、精确 Platform Release/Plan/target、payload manifest digest、Build Record 内部定位符与 Mock 签名字段；Definition 原文、绝对路径、操作者、机器名、密钥材料均禁止 |
| `pep.conformance-report/v1` | check ID/version、输入摘要、`pass|fail|skipped|not_applicable` 与证据；`skipped/not_applicable` 必须有机器原因；第一阶段任一适用 `fail` 或 `skipped` 阻断 |

现有 `docs/pep/examples/distribution-manifest.example.json` 是 PEP-0 已冻结的 `v0-mock` 输入，PEP3-A **不得只改 `schema_hint` 或原地重算它**。应新增正式 v1 valid fixture 并让 F-PACKAGE 从真实 staging 字节生成它；既有 PEP-0 Golden 保持逐字节不变。以后若要迁移旧示例，必须单独批准并重算所有直接下游 Golden。

Mock Signer 必须签署 F-PACKAGE 提供的**精确冻结投影字节**并可复验，输出固定、可识别的 mock algorithm/key ID，且 `IsTrusted=false`、`IsProduction=false`。本批准不选择真实算法、不引入密钥或证书。

### 3.5 单一 Forge Application 与后台处理边界

- PEP-3 最终只能实现一份 `IForgeApplication` 门面；Workbench/CLI/测试不得建立第二套业务 API；
- `F-PIPELINE` 是 Derivation Operation 唯一 Coordinator，只拥有 derivation 状态；不得依赖 F-PUBLISH；
- `F-PUBLISH` 独立拥有 PublishOperation；构建成功不得自动发布；
- 长操作由有界后台处理器执行。API 只有在幂等条目、Record 草稿与 Operation 均可读后返回 accepted；内存队列只是唤醒提示，重启必须扫描非终态持久对象恢复，不能把队列当权威；
- 同一 operation 同时最多一个有效 owner；状态变化与 durable outbox 仍遵守 DR-PEP-004 fence；
- 宿主关闭只请求取消并做有界等待。无法确认执行器进程树退出时保持非终态，下次启动经 attested takeover 恢复，不得把进程关闭写成成功或 canceled；
- 资源并行度和队列容量是配置与实测值，不在本 DR 编造默认数字。

## 4. PEP-3 模块批准候选

| ID | 模块 | 批准候选边界 |
|---|---|---|
| PEP3-EXEC | Mock Build Executor | 仅固定测试执行器 + 受管 staging；验证 start/cancel/process-tree/confirm-exited/result；不执行任意命令，不代表真实产品构建工具链 |
| PEP3-CONF | F-CONFORMANCE | 根据 Plan 能力集确定性裁剪检查；第一阶段无 Waiver；不发明各载荷判据 |
| PEP3-PKG | F-PACKAGE + Mock Signer | 真实读取受管 staging 字节，生成正式 v1 Payload/Distribution Manifest，调用冻结身份投影并签精确投影；不发布 |
| PEP3-PUB | F-PUBLISH | 只发布 sealed Candidate + succeeded Record；持久化幂等、PublishOperation/outbox、writer-fenced Release binding；binding 后恢复只能 succeeded |
| PEP3-PIPE | F-PIPELINE + Derivation 后台处理器 | 唯一 Derivation Coordinator；严格阶段、取消与四终态收口；不发布 |
| PEP3-APP | IForgeApplication 组合根 | 唯一应用门面，组合既有查询、PIPE 与 PUB；不含 WPF/CLI 私有规则 |

## 5. 实施波次与写者隔离

| 波次 | 内容 | 依赖与并行规则 |
|---|---|---|
| PEP3-A | §3 公共 DTO/Port/Schema/向量/内存替身修订 | **单一 Contract Editor 先行合并**；其他 Builder 不得自行补公共类型 |
| PEP3-B | 文件型 Staging/PublishOperation/Idempotency/Event/Release Store | A 后单独 Infrastructure Builder；不实现业务模块 |
| PEP3-C1 | Mock Build Executor | A/B 后；可与 C2/C3/C4 并行 |
| PEP3-C2 | F-CONFORMANCE | A 后；可并行 |
| PEP3-C3 | F-PACKAGE + Mock Signer | A/B 后；可并行 |
| PEP3-C4 | F-PUBLISH | A/B 后；只消费 A 的产物契约，不依赖 F-PIPELINE |
| PEP3-D | F-PIPELINE + 有界后台处理器 | B、C1、C2、C3 PASS 后；不得依赖 C4 实现 |
| PEP3-E | 单一 IForgeApplication 组合根 + 最终纵向集成 | C4、D 齐备后最后集成 |

每个生产模块一分支、一 Builder、一名未参与实现的 Reviewer。根 solution 与公共契约只由对应波次的 Integrator/Contract Editor 修改。审查只以 P0/P1 实质语义缺陷阻塞；纯格式与证据封装不得拖延实现。

## 6. PEP-3 最终验收

1. 成功链：Definition → Catalog/Validate/Resolve → 冻结 Plan → Materialize → Mock Build → Conformance → Package/Mock Sign → sealed Candidate → succeeded Record → Derivation succeeded；随后显式 Publish → binding/Receipt；
2. 打包身份链真实闭合：修改任一 payload 字节必须改变 payload digest、distribution_id、unsigned manifest digest 与 candidate_id；路径冲突/越界必须拒绝；
3. 失败/取消/process_lost 均先定稿匹配 Record 再进入 Operation 终态；seal 后崩溃的 Candidate 被 quarantine；
4. Publish binding 前崩溃为不可见 failed；binding 后任意崩溃恢复为同一 succeeded Receipt；
5. outbox 两崩溃窗口、幂等同 key 同/异 digest、双 Host owner/writer 竞争、Store 重启全部有真实文件适配器测试；
6. Mock Signer 永不声称 trusted/production；Distribution 不含 Factory、Definition、Plan 原文、宿主绝对路径或密钥；
7. 全套 PEP-0～3 回归通过，Release 0 warning / 0 error；测试数量只作报告，不代替上述语义断言。

## 7. 明确不在本次候选范围

- PEP-4、正式 Workbench/CLI 与 UI 视觉优化；已合入 UI Spike 只作可行性证据；
- PEP-5 与任何正式 2D/相机/DNN/3D 子产品；
- 真实构建工具链、任意脚本执行、远程执行器或云构建；
- 真实签名算法、密钥、证书、License 服务；
- C-PLUGIN、Standalone Service Payload、Platform Core/Runtime/Studio 修改；
- 长期数据库、对象存储、CDN、自动清理与保留策略；
- 任何具体并行度、Deadline、租约时长或性能承诺。

## 8. 停止条件

- 独立 Reviewer 发现 P0/P1，或 §3 任一公共面仍不能唯一回答；
- Human Architecture Owner 尚未批准 [DR-PEP-005](../../decisions/DR-PEP-005.md)；
- 实现需要越出 §4，或需要改变 PEP-0～2 已批准语义而本卡未登记；
- 模块试图以私有 DTO/Store/Manifest 绕开 PEP3-A。
