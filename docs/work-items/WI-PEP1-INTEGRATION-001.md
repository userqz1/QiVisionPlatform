# WI-PEP1-INTEGRATION-001 — PEP-1 三模块集成收口

| 字段 | 值 |
|---|---|
| 状态 | Builder complete · 待独立有限复审 |
| 批准依据 | `DR-PEP-002` |
| 集成基线 | `main@6557343` |
| 范围 | F-CATALOG + F-VALIDATOR + F-RESOLVER 与 PEP-0 公共契约 |

## 1. 目标与写集

本工作项只关闭独立审查的两个跨模块 P1：

1. `CM-1`：Catalog 与 Resolver 对版本范围的语法和比较语义不一致；
2. `CM-2`：审批样例未经真实 F-CATALOG 存储路径进入 Validator/Resolver，Release 内嵌 Capability 与独立 Capability 资产无一致性检查。

允许写入：

- `pep-dotnet/src/QiVision.Pep.Catalog/**`
- `pep-dotnet/src/QiVision.Pep.Resolver/**`
- `pep-dotnet/tests/QiVision.Pep.Catalog.Conformance/**`
- `pep-dotnet/tests/QiVision.Pep.Resolver.Conformance/**`
- `pep-dotnet/tests/QiVision.Pep.Pep1.Integration/**`
- `pep-dotnet/contracts/version-range/v1/**`
- `pep-dotnet/contracts/registries/error-registry.json`（仅 additive）
- `QiVisionPlatform.sln`
- 本工作项。

冻结面保持不变：PEP-0 公共 DTO/Port、身份投影、Product Definition/Application Schema、Golden、Projection Registry 和 Error Registry 既有条目。

## 2. CM-1 关闭值

`pep.version-range/v1` 统一为：

- 允许空格分隔的 `>` / `>=` / `<` / `<=` / `=` 比较器合取；
- 裸 SemVer 表示 SemVer precedence 相等，build metadata 不参与 precedence；
- 不支持 `||`、逗号、`*`、`x`、`X`；
- Catalog 和 Resolver 必须执行同一份 `vectors.json`。

本次不新增通用 SemVer 运行时模块，也不扩大 PEP-0 公共面。

## 3. CM-2 关闭值

集成 Conformance 使用单一 materializer，从已批准的 Product Definition 与三份 YAML 样例生成五类资产：

- `platform-release`
- `capability`
- `extension`
- `template`
- `feature`

所有资产必须通过真实 `FileAssetRepository` 持久化、校验和重读。Release 内嵌 Capability 与独立 Capability 按 `(capability_id, version)` 对齐并比较规范字节；任何漂移必须停止集成。

集成经 PEP-0 `OpenDefinitionQuery` / `ValidateDefinitionQuery` / `ResolveDefinitionQuery` DTO 的同一 Forge API slice 执行，不新建第二套公共 DTO。最终 Plan 必须复现冻结值：

`sha256:070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e`

## 4. Error Registry 与非阻塞项

独立 Reviewer 已接受 F-CATALOG 八个和 F-RESOLVER 三个 additive 错误码。`PEP.RESOLVER.UNSATISFIABLE` 只保留给后续 Pipeline Record/事件结构化表达；`ResolveDefinition` 查询继续以 `ResolutionResult.MinimalConflictSet` 返回已完成的无解结果，不把它改成错误响应。

`CM-3` 继续作为 PEP-2 输入：`ConditionalSaveAsync` 的 `null` 二义性，以及 License mapping 的长期 Owner；不阻塞 PEP-1 收口。

## 5. 完成条件

- [x] Catalog/Resolver 共享版本范围向量，两边均执行。
- [x] 五类资产经真实 FileAssetRepository 通路。
- [x] Release/Capability 重复事实一致性有正向与负向验证。
- [x] 三模块集成复现冻结 Plan digest。
- [x] PEP-0 回归与 Error Registry 唯一性保持通过。
- [ ] 原独立 Reviewer 对 `CM-1` / `CM-2` 作有限复审并 PASS。

