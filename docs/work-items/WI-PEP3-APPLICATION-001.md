# WI-PEP3-APPLICATION-001 — 单一 Forge Application 与 PEP-3 纵向集成

| 项目 | 内容 |
|---|---|
| 状态 | **Builder 实现完成；待独立 Reviewer** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@51d158dd9b59dd16eaf5ff17806073b4ab9f0415`（PEP3-D 已合并） |
| 批准依据 | [DR-PEP-005](../../decisions/DR-PEP-005.md) `PEP3-APP`、[DR-PEP-008](../../decisions/DR-PEP-008.md) |

## 1. 写集与保护面

```yaml
write_set:
  - QiVisionPlatform.sln
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/tests/QiVision.Pep.Pep3.Integration/**
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/ForgeApi.cs  # DR-PEP-008 additive only
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/ProjectionVersions.cs  # additive projection id only
  - pep-dotnet/contracts/application/v0.1/schema.json  # additive query/result only
  - pep-dotnet/contracts/registries/projection-registry.json  # additive only
  - pep-dotnet/contracts/registries/error-registry.json  # additive PEP.RESOURCE.NOT_FOUND only
  - pep-dotnet/src/QiVision.Pep.Pipeline/**  # observable progress + background failure containment
  - pep-dotnet/src/QiVision.Pep.Storage/FileStoreOperations.cs
  - pep-dotnet/tests/QiVision.Pep.Storage.Conformance/Program.cs
  - pep-dotnet/src/QiVision.Pep.Catalog/CatalogFileOperations.cs
  - pep-dotnet/src/QiVision.Pep.Catalog/FileDefinitionRepository.cs
  - pep-dotnet/src/QiVision.Pep.Catalog/FileAssetRepository.cs
  - pep-dotnet/tests/QiVision.Pep.Catalog.Conformance/Program.cs
  - decisions/DR-PEP-008.md
  - docs/work-items/WI-PEP3-E-CATALOG-SNAPSHOT-001.md
  - docs/work-items/WI-PEP3-APPLICATION-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
  - docs/pep/QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md
  - docs/pep/QiVision_Forge_引擎模块与接口_v0.1.md
protected:
  - pep-dotnet/src/QiVision.Pep.Domain/Canonicalization/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/PepIdentityProjection.cs
  - pep-dotnet/contracts/product-definition/**
  - pep-dotnet/contracts/plan-core/**
  - pep-dotnet/contracts/payload-manifest/**
  - pep-dotnet/contracts/distribution-manifest/**
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
```

## 2. 唯一应用门面

`ForgeApplication` 是 PEP-3 唯一 `IForgeApplication` 实现。它只组合批准的模块与 Port：

- Definition/Catalog 查询与保存委托 F-CATALOG；
- Validate/Resolve 委托 F-VALIDATOR/F-RESOLVER；
- Start/Cancel 与 Derivation 查询委托 F-PIPELINE 和持久 Store；
- Candidate Manifest 先经 F-PACKAGE 的完整验证读取器验证；
- Publish 只在显式 `PublishCandidate` 请求中调用 F-PUBLISH，不从派生成功自动发布；
- Workbench、CLI 与测试不得绕过此门面复制 Catalog Snapshot、Resolver、Package 或 Publish 规则。

本卡不实现 WPF、CLI、第二套 Forge API、真实构建工具链、正式签名/密钥、License 服务或正式子产品。

## 3. DR-PEP-008 实施

1. additive 增加 `GetCatalogSnapshotQuery`、`CatalogSnapshot` 与
   `IForgeApplication.GetCatalogSnapshotAsync`；原有 19 个操作不删不改；
2. `pep.catalog-snapshot/v1` 固定包含 platform-release、capability、extension、template、feature，
   完整分页后按 `(kind,id,version,digest)` Ordinal 排序并用冻结 CanonicalJson 规范化；
3. `snapshot_id = catalog-sha256-<SHA-256(canonical projection)>`；
4. Resolve 由同一私有实现重算当前投影，失配返回
   `PEP.RESOLVER.INPUT_INTEGRITY` + `rule_id=catalog_snapshot_mismatch`，不产 Plan、不自动升级；
5. Application Schema 与 Projection Registry 仅 additive 增加上述机器面。

通用查询缺失使用 additive `PEP.RESOURCE.NOT_FOUND`（`not_found / PEP3-APP /
after_external_change`）；Snapshot 失配不新增错误码。所有 F-CATALOG、F-PIPELINE 与
F-PUBLISH 异常必须映射到 Error Registry 既有稳定码；模块细分原因保留在 `rule_id`。

## 4. 纵向行为与恢复

- F-PIPELINE 每个 materialize/build/conformance/package/seal 产物只通过带 owner fence 的
  同 stage `Running → Running` 原子进度事件公开；`ListOperationArtifacts` 从持久事件读取，
  不枚举 staging 私有目录；
- 后台处理器同时隔离单项 worker 与启动恢复扫描异常并交给独立诊断回调；单个坏 Operation
  或一次扫描竞态不得关闭处理器或取消其他任务；宿主可调用
  `RecoverNowAsync` 触发持久非终态扫描，但轮询节奏仍由组合根决定；
- 启动时先完成持久恢复扫描再开放 signal worker，避免同一 Operation 被恢复路径与提示路径并行执行；
- PublishOperation 本阶段不新增后台扫描公共面。显式同请求重试由 F-PUBLISH 从持久
  Operation/binding/outbox 幂等收敛；不得伪造未批准的第二个恢复协调器；
- 根解决方案统一登记 PEP-3 已实现模块、Conformance 与本纵向集成项目。

真实纵向测试触发了既有读路径与原子文件替换的 Windows sharing conflict。修复位于
Catalog/Storage 文件原语：读流使用 `FileShare.ReadWrite | FileShare.Delete`；已经刷盘的临时文件
在替换目标遇到 Windows 瞬态 sharing/access-denied 时执行有界重试，超过边界仍抛出原异常，
不得无限等待或把永久权限错误伪装为成功。受控负向测试故意以不允许 delete-sharing 的句柄
占用目标文件，证明占用释放后原子替换完成。它不放宽写锁、CAS、fence、fsync 或不可变性规则，
也不在 Application 层用重试掩盖竞态。

## 5. Builder 验证结果

- `dotnet format QiVisionPlatform.sln --verify-no-changes --no-restore`：PASS；
- 根解决方案 Release：0 warning / 0 error；
- PEP3 Integration：4/4 PASS，覆盖 Catalog Snapshot/Resolve stale、公共错误元数据、
  完整派生→Candidate→Manifest→显式发布、重启后身份/Record/Receipt/Event 稳定；
- PEP3 Integration 独立进程连续重复运行 30/30 PASS；
- Pipeline Conformance：9/9 PASS，含 worker 单项失败与启动恢复扫描失败后继续处理的负向场景；
- Catalog Conformance：11/11、Storage Conformance：19/19，均含受控 Windows sharing conflict；
- PEP-0～3 共 15 个测试程序、177/177 PASS；
- 冻结 Golden、Manifest Schema 与 `PepIdentityProjection` 公式未修改。

Builder 完成不等于 Reviewer PASS、合并授权或 PEP-4 开工授权。
