# WI-PEP1-FRESOLVER-001 — 确定性能力求解与 Plan Core

| 项目 | 内容 |
|---|---|
| 状态 | READY FOR INDEPENDENT REVIEW |
| 授权 | [DR-PEP-002](../../decisions/DR-PEP-002.md) |
| Builder | Codex（F-RESOLVER 唯一写者） |
| Reviewer | Claude（独立只读） |
| 基线 | `main@6d1d9ef`；唯一契约输入为 `main@5f295cf` 的 PEP-0 公共契约 |
| 风险 | Contract / deterministic identity |

## 1. 目标与边界

实现 F-RESOLVER：从已校验 Product Definition 的显式 Capability 根集合计算 `requires` 闭包，处理 `excludes`、Release/Extension/Template 精确版本选择与兼容约束，产出目标中立 `pep.plan-core/v1` 和 Resolved Plan envelope；无解时返回稳定的 subset-minimal `constraint_id` 集及解释。

不实现 F-CATALOG/F-VALIDATOR/F-PIPELINE，不生成文件、不写 Plan Blob，不修改任何 PEP-0 公共 DTO/Port/身份投影/Registry/Golden。

## 2. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Resolver/**
  - pep-dotnet/tests/QiVision.Pep.Resolver.Conformance/**
  - pep-dotnet/contracts/plan-core/v1/**
  - docs/work-items/WI-PEP1-FRESOLVER-001.md
protected:
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/contracts/registries/**
  - pep-dotnet/contracts/product-definition/**
  - pep-dotnet/contracts/application/**
  - docs/pep/examples/**
  - QiVisionPlatform.sln
  - runtime-cpp/**
  - studio-dotnet/**
```

## 3. 实现约束

- 多解顺序：SemVer 优先级降序 → 完整版本串 Ordinal 升序 → 资产摘要升序。
- Capability/Extension/Template/Artifact/Contribution 按 Identity Contract 集合键排序；非规范路径、重复键和摘要不符直接拒绝，不降级为普通无解。
- `plan_core` 不含 target、`resolved_utc`、`variant_id` 或 `plan_digest`；时间只在 envelope 中。
- 使用现有 `IAssetRepository`。PEP-0 未冻结资产 bytes 机器形状，因此本模块在 `ResolverAssets.cs` 定义可定位的严格 JSON 投影（未知字段拒绝）。集成由 Adapter 把 F-CATALOG 输出映射到该形状，不扩展公共 DTO/Port。

## 4. Error Registry additive 提案（本分支不落 Registry）

| code | category | owner_module | retryability | 理由 |
|---|---|---|---|---|
| `PEP.RESOLVER.UNSATISFIABLE` | `conflict` | `F-RESOLVER` | `after_external_change` | 组合约束无解；携带稳定 subset-minimal 冲突集 |
| `PEP.RESOLVER.INPUT_INTEGRITY` | `integrity` | `F-RESOLVER` | `after_external_change` | AssetRepo 返回摘要不符、非规范路径或重复身份键 |
| `PEP.RESOLVER.INVALID_CONSTRAINT` | `validation` | `F-RESOLVER` | `never` | 已校验输入中仍出现无法解释的 SemVer/兼容约束，防止自动放宽 |

上述仅供独立 Reviewer 裁定；本 Work Item 没有修改 Error Registry，现有 `error_registry_is_unique` 不受影响。

## 5. 验收与证据

`QiVision.Pep.Resolver.Conformance` 是无第三方包的独立可执行项目，覆盖 Schema 正/负向量、批准 fixture 锚点、传递闭包、Release/Capability/Extension 版本 tie-break、稳定冲突集和资产完整性失败。

```text
dotnet build pep-dotnet/tests/QiVision.Pep.Resolver.Conformance/QiVision.Pep.Resolver.Conformance.csproj -c Release --nologo
dotnet run --project pep-dotnet/tests/QiVision.Pep.Resolver.Conformance/QiVision.Pep.Resolver.Conformance.csproj -c Release --no-build
dotnet run --project pep-dotnet/tests/QiVision.Pep.Conformance/QiVision.Pep.Conformance.csproj -c Release
```

当前本机结果：Release `0 warning / 0 error`；Resolver Conformance `7/7 PASS`；PEP-0 Conformance `39/39 PASS`。批准 fixture 通过 PEP-0 `PepIdentityProjection` 复现 `plan_digest=sha256:070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e`，且 canonical Plan Core 与冻结 Golden 逐字节相同。

## 6. 停止条件

需要修改冻结公共契约、Registry 既有条目、批准 fixture/Golden，或需要引入外部包时停止并升级；不由 Builder 自行扩大范围。
