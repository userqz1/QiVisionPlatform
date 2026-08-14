# WI-PEP2-START-CLOSURE-001 — PEP-2 开工收口与 CM-3 契约修订候选

| 项目 | 内容 |
|---|---|
| 状态 | Builder 完成，待 Codex 架构语义审核；CM-3 候选已由 Human Architecture Owner 经 [DR-PEP-003](../../decisions/DR-PEP-003.md) 批准（批准输入 `aaa22cd`，含两条实施附加条件） |
| Builder | Claude（本卡唯一写者） |
| 基线 | `main@53ccbb7`（PEP-1 已于 `2a7f611` 收口） |
| 性质 | 仅状态索引修正 + 契约修订候选 + DR 草稿；**不含任何 PEP-2 生产实现，不修改 PEP-0/PEP-1 公共 DTO、Port、Schema、Golden、Registry** |

## 1. 写集

```yaml
write_set:
  - docs/work-items/README.md
  - docs/pep/README.md
  - docs/work-items/WI-PEP2-START-CLOSURE-001.md
  - decisions/DR-PEP-003.md
read_only:
  - docs/pep/**
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-002.md
  - pep-dotnet/**
protected:
  - pep-dotnet/src/**
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - pep-dotnet/testing/**
  - pep-dotnet/tests/**
  - contracts/**
  - QiVisionPlatform.sln
```

## 2. CM-3 候选一：ConditionalSave 三态结果

**问题**（PEP-1 审查登记）：`IDefinitionRepository.ConditionalSaveAsync` 返回 `DefinitionSaveResult?`，同一个 `null` 表达"Definition 不存在"与"source revision 冲突"，Forge Application 无法映射 Application Contract 的结构化 `not_found` / `concurrency` 分支。

**候选修订**（PEP-0 公共契约，待 DR-PEP-003 批准后由单一 Contract Editor 实施）：

```csharp
public enum DefinitionSaveOutcome
{
    Saved,
    NotFound,
    RevisionConflict
}

public sealed record DefinitionConditionalSaveResult(
    DefinitionSaveOutcome Outcome,
    DefinitionSaveResult? Saved);
```

`IDefinitionRepository.ConditionalSaveAsync` 返回值由 `ValueTask<DefinitionSaveResult?>` 改为：

```csharp
ValueTask<DefinitionConditionalSaveResult>
```

**候选不变量**：

1. `Outcome == Saved` 时 `Saved` 必须为非空 `DefinitionSaveResult`；
2. `Outcome == NotFound` 或 `RevisionConflict` 时 `Saved` 必须为 `null`；
3. 两种失败结局都不得写入任何字节（现有"锁内读-比对-原子替换"语义不变，仅细分失败原因的可观察性）；
4. Forge Application 映射：`NotFound` → `rejected` + `PepErrorCategory.NotFound`；`RevisionConflict` → `rejected` + `PepErrorCategory.Concurrency`；
5. 保留既有 `PEP.DEFINITION.REVISION_CONFLICT`（零修改）；additive 新增 `PEP.DEFINITION.NOT_FOUND`（category `not_found`、owner `F-CATALOG`、retryability `after_external_change`），不修改任何既有 Error Registry 条目；
6. 验收必须包含两条**独立**测试：目标 Definition 不存在 → `NotFound`；存在但 revision 陈旧 → `RevisionConflict`——证明两种失败可观察地区分，且两者之后重读存储内容不变。

**影响面**：`IDefinitionRepository`（Port 签名）、`InMemoryDefinitionRepository`（PEP-0 testing）、`FileDefinitionRepository`（F-CATALOG）、相关 Conformance 断言、Error Registry additive 一条。属破坏性签名变更，实施必须一次完成并先于 PEP-2 其余波次合并（见 DR-PEP-003 顺序 PEP2-A）。

## 3. CM-3 候选二：License mapping Owner 冻结

**候选责任划分**（冻结为 PEP 语义，不新建代码）：

1. **F-VALIDATOR**：只检查 `feature_map` 中 Capability 键与 Feature 值的**资产引用存在且完整性有效**（现状已实现）；不判断闭包归属。
2. **F-RESOLVER**：**唯一** Owner 负责判定 `feature_map.keys ⊆ resolved capability closure`（现状已实现：`license-feature:owner:<capability_id>` 冲突）。
3. Capability 存在于 Catalog 但不属于最终能力闭包时：Validator **可以通过**；Resolver **必须**返回 completed `ResolutionResult`，其 `MinimalConflictSet` 为稳定冲突集；**不得**把业务无解表达为异常/系统错误（`PEP.RESOLVER.UNSATISFIABLE` 仍仅限未来 Pipeline Record/事件表达，维持 DR-PEP-002 复审限定）。
4. 第一阶段不实现 License 服务、不做真实授权校验（DR-PEP-001 OD-PEP-04 不变）。

**对应跨模块 Conformance 场景（PEP-2 集成期加入）**：

> `license_owner_split_is_observable`：向真实 FileAssetRepository 物化批准目录后，构造 Definition：`capabilities = [cap.studio.shell]`，`feature_map = { "cap.device.acquisition.core": "feature.mock.camera-basic" }`（该 Capability 存在于 Catalog、但不在闭包内）。断言：(a) F-VALIDATOR 对同一 OpenedDefinition 返回 0 条 Finding；(b) F-RESOLVER 返回 completed `ResolutionResult`，`Plan == null`，`MinimalConflictSet` 恰含 `license-feature:owner:cap.device.acquisition.core` 且两次运行逐字节稳定；(c) 全程无异常逃逸。

## 4. 本卡完成证据

- 两处状态索引最小修正（`docs/work-items/README.md` §PEP implementation、`docs/pep/README.md` 头表新增一行）；
- 本 WI 与 [DR-PEP-003](../../decisions/DR-PEP-003.md)（DRAFT · NOT APPROVED）新增；
- 未触碰任何代码、Schema、Golden、Registry、已批准 DR；
- UTF-8/围栏/本地链接/`git diff --check`/工作树干净逐项验证（结果见提交报告）。

## 5. 停止条件

- 任何一项候选无法在"不修改既有批准语义"的前提下表达；
- 需要触碰 protected 路径才能完成状态修正。
