# WI-PEP3-CONTRACT-001 — PEP3-A 公共契约与机器制品收口

| 项目 | 内容 |
|---|---|
| 状态 | Builder 完成，待独立语义审查 |
| 批准依据 | [DR-PEP-005](../../decisions/DR-PEP-005.md) / `PEP3-A` |
| 基线 | `main@4dd92559b67d0402c40b32430b8a81f9b834de05` |
| Builder | Codex（本卡单一 Contract Editor） |

## 1. 范围

- 新增 `IStagingArtifactStore`、`BuildOutputRef` 与经摘要验证的 `StagedArtifactContent`；
- 将 `BuildExecutionResult.Outputs` 窄改为 `IReadOnlyList<BuildOutputRef>`；
- 为 `ICandidateStore` 增加 sealed Distribution 精确字节读取，并同步内存与文件实现；
- 为 `IReleaseRepository` 增加 writer 观察、显式过期接管、续租、释放与 `OwnerFence` 提交；
- 新增并执行 `pep.build-execution-request/v1`、`pep.payload-manifest/v1`、`pep.distribution-manifest/v1`、`pep.conformance-report/v1` 的 Schema 与正负向量；
- 保留 PEP-0 身份投影、既有 Golden、Error Registry 与旧 `v0-mock` 示例逐字节不变。

本卡不实现文件型 Staging/Release Repository、Mock Build Executor、F-CONFORMANCE、F-PACKAGE、F-PUBLISH、F-PIPELINE 或 Forge Application；这些只可在 PEP3-A 合并并独立审查通过后消费本卡公共面。

## 2. 契约快照

- 开工边界：`DR-PEP-005`；
- 上游代码：PEP-0～2 已合入的 `main@4dd92559b67d0402c40b32430b8a81f9b834de05`；
- 身份与规范化：PEP-0 `CanonicalJson`、`PepIdentityProjection` 与 Projection Registry，只读；
- 旧 `v0-mock` 示例与全部 Golden 只读。

## 3. 依赖与交付关系

PEP3-A 是 PEP3-B～E 的唯一公共契约输入。只有本卡合并并取得独立 Reviewer PASS 后，后续模块才可消费这些 DTO、Port 与机器制品；发现缺口时必须回到公共契约流程，不得在模块内建立平行形状。

## 4. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/Operations.cs
  - pep-dotnet/src/QiVision.Pep.Contracts/Ports/RepositoryPorts.cs
  - pep-dotnet/src/QiVision.Pep.Storage/FileCandidateStore.cs
  - pep-dotnet/testing/QiVision.Pep.Testing/InMemoryPublicationStores.cs
  - pep-dotnet/testing/QiVision.Pep.Testing/InMemoryStagingArtifactStore.cs
  - pep-dotnet/contracts/build-execution-request/**
  - pep-dotnet/contracts/payload-manifest/**
  - pep-dotnet/contracts/distribution-manifest/**
  - pep-dotnet/contracts/conformance-report/**
  - pep-dotnet/tests/QiVision.Pep.Conformance/Program.cs
  - pep-dotnet/tests/QiVision.Pep.Storage.Conformance/Program.cs
  - docs/work-items/WI-PEP3-CONTRACT-001.md
  - docs/work-items/WI-PEP3-START-CLOSURE-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
protected:
  - pep-dotnet/src/QiVision.Pep.Domain/Canonicalization/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
  - pep-dotnet/contracts/product-definition/**
  - pep-dotnet/contracts/application/**
  - pep-dotnet/contracts/plan-core/**
  - pep-dotnet/contracts/projections/**
  - pep-dotnet/contracts/registries/error-registry.json
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - decisions/**
  - QiVisionPlatform.sln
```

## 5. 已落实的不变量

### 3.1 Staging

- `operation_id + CanonicalRelativePath` 是作用域键；同键同字节重放返回 `false`，同键异字节拒绝；
- 写入和读取均复算 `ArtifactRef.Digest`，输入字节由 Store 复制后持有；
- quarantine 是不可消费状态而非删除，原因不得被另一原因静默覆盖；
- `BuildOutputRef` 在构造入口拒绝空 Artifact 身份与空 media type。

### 3.2 Candidate sealed content

- `Available` 当且仅当返回 sealed Snapshot 与精确 Distribution 字节；其余三态禁止携带内容；
- 文件实现读取时持有 Candidate 锁并复用路径/reparse 防护；缺载荷或损坏返回 `IntegrityFailure`；
- quarantine 后只返回 `NotSealed`，不得继续暴露已封存字节；
- seal 的两个组成文件先执行 write-through 与落盘刷新，再通过目录移动公开。

### 3.3 Release writer

- 普通 acquire 只在 writer 为空时成功，即使旧租约已过期也不得暗抢；
- expired takeover 在同一锁内核对 Store 权威时钟与 expected epoch，竞争者恰一成功；
- writer epoch 单调递增，clean release 后也不复用；旧、过期或不匹配 fence 不能 renew/release/commit；
- 查询与 Receipt 重建不依赖 writer lease；失败结果不得夹带 OwnerLease。

### 3.4 机器制品

- Build Request 不含命令字符串或宿主路径，并要求 `staging_scope_id == operation_id`；
- Payload 路径唯一、规范且在 Windows target 下执行大小写折叠碰撞拒绝；
- Distribution Manifest 显式包含 `packaging_profile_id/version`，其 payload digest 与 `distribution_id` 由冻结投影复算；
- Conformance 的 `skipped/not_applicable` 必须携带机器原因，未知 outcome 拒绝；
- 正式 v1 fixture 为 additive 新制品，未改写已冻结 `v0-mock` 示例或摘要。

## 6. Acceptance

1. 四个新增公共面足以让 PEP3-B/C 模块只消费公共契约，而不再私建机器形状；
2. Release writer 完整落实“普通获取不抢过期租约、显式接管、旧 fence 零写入”；
3. Candidate sealed 内容读取把“可读取”与“可信且可发布”保持分离；
4. 四组机器 Schema、向量和冻结身份投影一致，包含 packaging profile 与 payload 身份链；
5. PEP-0～2 冻结面、旧 Golden、Error Registry 既有条目和未批准 PEP-3 模块均未被修改。

## 7. Required commands

- **REQUIRED** `dotnet build QiVisionPlatform.sln -c Release --no-restore`
- **REQUIRED** `dotnet run --project pep-dotnet/tests/QiVision.Pep.Conformance/QiVision.Pep.Conformance.csproj -c Release --no-build`
- **REQUIRED** `dotnet run --project pep-dotnet/tests/QiVision.Pep.Storage.Conformance/QiVision.Pep.Storage.Conformance.csproj -c Release --no-build`
- **REQUIRED** 逐个运行 Catalog、Validator、Resolver、Materializer、Provenance、PEP-1 Integration 与 PEP-2 Integration 的 Release 测试项目。
- **REQUIRED** `dotnet format QiVisionPlatform.sln --verify-no-changes --no-restore`

## 8. Evidence

| Evidence | 真实结果 |
|---|---|
| Release build | `dotnet build QiVisionPlatform.sln -c Release --no-restore`，0 warning / 0 error |
| PEP-0 | `QiVision.Pep.Conformance`，51/51 PASS |
| Storage | `QiVision.Pep.Storage.Conformance`，8/8 PASS |
| PEP-1/2 modules and integration | Catalog 10/10、Validator 7/7、Resolver 8/8、Materializer 9/9、Provenance 8/8、PEP-1 3/3、PEP-2 2/2 |
| Formatting | `dotnet format QiVisionPlatform.sln --verify-no-changes --no-restore`，PASS |
| Scope and docs | Governance `LAYOUT-001 / DOC-001 / SCOPE-002 / SCOPE-003` PASS |

以上是 Builder 运行结果，不替代独立 Reviewer 的语义判断。未单独提供 Evidence Manifest，因此 `EVIDENCE-003` 保持 `NOT_VERIFIED`，但不改变已真实执行的构建与测试结果。

## 9. Stop conditions

- 独立 Reviewer 发现 P0/P1；
- 任一后续模块仍必须私建公共 DTO、Store 语义或 Manifest 形状才能实现；
- 正式 v1 向量不能由冻结身份投影复算；
- 修复需要改动 PEP-0～2 身份投影、Golden、Error Registry 既有条目或 DR-PEP-005 未批准范围。

## 10. Done checklist

- [x] 公共 DTO/Port 与内存适配器完成；
- [x] Candidate 文件读取与重启/损坏 Conformance 完成；
- [x] 四组机器 Schema 与正负向量完成；
- [x] 全解决方案构建及全部 PEP-0～2 回归通过；
- [x] 写集、受保护路径、Markdown 链接与围栏检查通过；
- [ ] 独立 Reviewer 给出 PASS；
- [ ] Integrator 合并到本地 main；
- [ ] PEP3-B/C 后续波次解锁。
