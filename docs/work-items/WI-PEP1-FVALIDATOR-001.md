# WI-PEP1-FVALIDATOR-001 — F-VALIDATOR

| 项目 | 内容 |
|---|---|
| 状态 | READY FOR INDEPENDENT REVIEW |
| 授权 | [DR-PEP-002](../../decisions/DR-PEP-002.md) |
| Builder | Codex（唯一写者） |
| 基线 | `main@6d1d9ef5ecd639eb5b98d5d622c853e73537fcb4`；唯一契约输入为 PEP-0 `5f295cf172a66a57b6443ac5cfec79f85e23d42d` |

## 写集与边界

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Validator/**
  - pep-dotnet/tests/QiVision.Pep.Validator.Conformance/**
  - docs/work-items/WI-PEP1-FVALIDATOR-001.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/contracts/**
  - docs/pep/**
  - decisions/**
protected:
  - QiVisionPlatform.sln
  - Directory.Build.props
  - public DTO/Ports、Identity、Schema/向量/Golden/Registry
  - runtime-cpp/**
  - studio-dotnet/**
```

F-VALIDATOR 复用 PEP-0 `ProductDefinitionParser` 做形状校验，只经 `IAssetRepository` 检查 Platform Release、Capability、Extension、Template/Brand 与 Feature 引用是否至少有一个完整性有效候选。它返回完整、按 `(rule_id, location, message)` Ordinal 排序的 Finding 集；不解释 `requires/excludes`、不选择版本、不计算依赖闭包。

`OpenedDefinition` 入口还校验 source/semantic digest、投影版本与摘要字段一致性，并对设备地址、阈值、密钥、客户/Project/Recipe、绝对路径和仓库 commit 等禁止属性给出 JSONPath 定位；未知属性仍由冻结的 PEP-0 Parser 拒绝。

## Error Registry additive 提案

| code | category | owner_module | retryability | 理由 |
|---|---|---|---|---|
| 无 | — | — | — | Application Contract 将业务校验失败表达为 `completed ValidationResult` 的 Findings，而不是 `PepError`；本实现不虚构重复错误码。Catalog Port 的基础设施异常保持异常，不冒充定义 Finding。若 Coordinator 需要跨层错误映射，应由其 Work Item 另行提案。 |

因此本工作项不修改 Error Registry；既有 `error_registry_is_unique` 约束不受影响。

## 验收证据

- `dotnet build pep-dotnet/tests/QiVision.Pep.Validator.Conformance/QiVision.Pep.Validator.Conformance.csproj -c Release`：0 warning / 0 error。
- `dotnet run --project pep-dotnet/tests/QiVision.Pep.Validator.Conformance/QiVision.Pep.Validator.Conformance.csproj -c Release`：7/7 PASS。
- `dotnet run --project pep-dotnet/tests/QiVision.Pep.Conformance/QiVision.Pep.Conformance.csproj -c Release`：PEP-0 回归 39/39 PASS（含 `error_registry_is_unique`）。
- 场景覆盖批准 Definition、全部缺失引用不短路、完整性失败、直接构造类型的 PEP-0 形状复用、未知/禁止字段、OpenedDefinition 摘要完整性，以及“不做依赖求解”边界。

独立 Reviewer 尚未给出 Verdict；本记录不声称 PASS 或合并授权。
