# WI-PEP1-FCATALOG-001 — F-CATALOG 文件系 Repository

| 项目 | 内容 |
|---|---|
| 状态 | READY FOR INDEPENDENT REVIEW |
| 授权 | [DR-PEP-002](../../decisions/DR-PEP-002.md) |
| Builder | Codex（本工作项唯一 Builder） |
| 分支基线 | `main@6d1d9ef`；唯一 PEP-0 公共契约输入为 `main@5f295cf` |
| 目标 | 在冻结 Port 后实现第一阶段 Definition 与 Asset 文件 Repository |

## 写集与边界

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Catalog/**
  - pep-dotnet/tests/QiVision.Pep.Catalog.Conformance/**
  - docs/work-items/WI-PEP1-FCATALOG-001.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - docs/pep/**
  - decisions/DR-PEP-002.md
protected:
  - QiVisionPlatform.sln
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - pep-dotnet/registries/**
  - decisions/**
  - runtime-cpp/**
  - studio-dotnet/**
```

## 实现与验收

- `FileDefinitionRepository`：稳定列举/打开/create-if-absent/source-revision CAS；跨进程锁串行化同一 Definition 写入，临时文件落盘后同目录原子移动，陈旧 revision 不覆盖。
- `FileAssetRepository`：`(kind,id,version)` 单槽不可变；文件名绑定 SHA-256，put/get/enumerate 都执行摘要校验，不返回近似版本；精确 SemVer 或比较器合取范围；稳定游标分页。
- 所有路径组件采用保守 ASCII 语法，解析后再次验证根目录包含关系，并拒绝既有 reparse point；恢复遗留的 `.pending-*` 文件不进入可见枚举。
- Conformance 覆盖成功、双写竞争、摘要/快照伪造、不可变冲突、篡改、分页/范围、路径逃逸与恢复临时文件。

执行命令：

```text
dotnet build pep-dotnet/src/QiVision.Pep.Catalog/QiVision.Pep.Catalog.csproj -c Release
dotnet run --project pep-dotnet/tests/QiVision.Pep.Catalog.Conformance/QiVision.Pep.Catalog.Conformance.csproj -c Release
```

## Error Registry additive 提案

本分支不修改 Registry。以下代码由 `CatalogException` 发出，需由独立 Reviewer 裁定后再由 Contract Owner additive 登记；均不改变既有条目。

| code | category | owner_module | retryability | 理由 |
|---|---|---|---|---|
| `PEP.CATALOG.INVALID_PATH` | validation | F-CATALOG | never | 查询/写入路径组件非法或可能逃逸根目录 |
| `PEP.CATALOG.INVALID_CURSOR` | validation | F-CATALOG | never | 不透明分页游标不可解码 |
| `PEP.CATALOG.INVALID_VERSION_RANGE` | validation | F-CATALOG | never | 版本范围不属于第一阶段支持的精确 SemVer/比较器合取语法 |
| `PEP.CATALOG.DEFINITION_INTEGRITY` | integrity | F-CATALOG | never | Definition 原字节、摘要或语义投影不一致/不可解析 |
| `PEP.CATALOG.DEFINITION_IDENTITY_MISMATCH` | conflict | F-CATALOG | never | 路径/命令身份与 Definition 内容身份不同，或保存企图改身份 |
| `PEP.CATALOG.ASSET_DIGEST_MISMATCH` | integrity | F-CATALOG | never | 声明摘要、文件名摘要与实际字节不一致 |
| `PEP.CATALOG.ASSET_IMMUTABLE_CONFLICT` | conflict | F-CATALOG | never | 已有 `(kind,id,version)` 被请求绑定到不同摘要 |
| `PEP.CATALOG.STORAGE_CORRUPT` | integrity | F-CATALOG | after_external_change | 文件布局、多载荷单槽或 I/O 状态已损坏，需外部修复 |

## 公共契约升级项（本分支不处理）

1. `IDefinitionRepository.ConditionalSaveAsync` 以同一个 `null` 表达“对象不存在”和“source revision 冲突”，无法直接映射 Application Contract 的结构化 `not_found`/`concurrency` 分支；需公共契约 Owner 决定是否增加判别结果。
2. 冻结的 `ProductDefinitionParser` 只接受严格 JSON，不能表达合法的“仅注释变化”源文件；本工作项以仅格式变化证明 source revision 与 semantic digest 分离。若 Product Definition Git 权威源必须支持 YAML/注释，需由公共 codec 契约单写者另行批准，F-CATALOG 不自行增加第二套解析规则。

上述两项不影响当前两个 Port 的可执行存储语义，但 Forge API 精确错误映射或 YAML 权威源启用前必须收口。
