# WI-PEP2-CM3-001 — PEP2-A 公共契约修订

| 项目 | 内容 |
|---|---|
| 状态 | Builder 完成，待独立语义审查 |
| 批准依据 | `DR-PEP-003` / `PEP2-CM3` |
| 基线 | `main@296e5f4` |
| Builder | Codex |

## 范围

- 将 `IDefinitionRepository.ConditionalSaveAsync` 从 nullable 二义结果改为 `Saved / NotFound / RevisionConflict` 三态结果；
- 在公共结果对象构造处拒绝 Outcome/Payload 非法组合；
- 同步内存与文件 Repository，并保证两种失败均不写入；
- Error Registry additive 新增 `PEP.DEFINITION.NOT_FOUND`，不修改既有条目；
- 以真实文件 Catalog 固化 Validator/Resolver 的 License mapping Owner 分工。

不修改 Identity 投影、Product Definition/Application Schema、Golden、版本范围契约或 Resolver 业务实现。

## 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/Documents.cs
  - pep-dotnet/src/QiVision.Pep.Contracts/Ports/RepositoryPorts.cs
  - pep-dotnet/src/QiVision.Pep.Catalog/CatalogException.cs
  - pep-dotnet/src/QiVision.Pep.Catalog/FileDefinitionRepository.cs
  - pep-dotnet/testing/QiVision.Pep.Testing/InMemoryDefinitionRepository.cs
  - pep-dotnet/contracts/registries/error-registry.json
  - pep-dotnet/tests/QiVision.Pep.Conformance/Program.cs
  - pep-dotnet/tests/QiVision.Pep.Catalog.Conformance/Program.cs
  - pep-dotnet/tests/QiVision.Pep.Pep1.Integration/Program.cs
  - docs/work-items/WI-PEP2-CM3-001.md
protected:
  - pep-dotnet/src/QiVision.Pep.Domain/Canonicalization/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
  - pep-dotnet/contracts/product-definition/**
  - pep-dotnet/contracts/application/**
  - pep-dotnet/contracts/projections/**
  - docs/pep/examples/canonicalization/**
```

## 验收

- Release 全解决方案构建零警告、零错误；
- PEP-0、Catalog、Validator、Resolver、PEP-1 Integration 全部回归；
- 缺失 Definition 与陈旧 Revision 可观察地区分，失败后存储字节不变；
- 四类非法 Outcome/Payload 组合在进入公共调用链前被拒绝；
- `license_owner_split_is_observable` 使用真实文件 Catalog，重复求解的冲突集稳定。

