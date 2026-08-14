# WI-PEP-WORKBENCH-UI-SPIKE-001 — PEP Workbench UI 组件体系与可运行样板

| 项目 | 内容 |
|---|---|
| 状态 | Reviewer 有限复审 **PASS**（2026-08-14）；作为隔离 Spike 证据合并到本地 `main`。**Reviewer 的 PASS 不是人类批准**，不构成契约、技术栈或视觉规范批准 |
| 类型 | **隔离 Spike**。不是正式 Workbench 产品实现，不接入产品主构建 |
| 基线 | `main@df30c5c`。工作期间 main 由并行工作项从 `26115f0` 推进到 `df30c5c`；本工作项已重基到当前 main，两者无写集重叠（见 §11） |
| 分支 | `claude/pep-workbench-ui-foundation-001`（仅本地，未推送、未合并） |
| Builder | Claude |
| Reviewer | Codex（UI 架构与工程语义审核，第一轮只读） |
| 依据 | [DR-PEP-001](../../decisions/DR-PEP-001.md) 批准的 Workbench 边界；[PEP 产品功能与 Workbench 设计 v0.1](../pep/QiVision_PEP_产品功能与Workbench设计_v0.1.md)；[PEP Application Contract 最小候选 v0.1](../pep/QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md) |

## 1. 目标

为 PEP Workbench 准备一套可长期迭代的 UI 组件体系，并用可运行的 WPF Component Gallery 验证：视觉结构、交互状态、组件复用、MVVM 边界。

Spike 要回答四个问题：

1. 组件应如何划分为通用 / PEP 专属 / 未来派生产品三类？
2. 一套统一的 UI 状态模型能否覆盖全部页面而不产生页面私有状态词汇？
3. “UI 只调用已批准 Application API、不重实现业务规则”的边界在实现中守得住吗？
4. 只用 .NET/WPF 原生能力，不引第三方 UI 依赖，够用吗？

## 2. 范围

**在范围内**

- 设计令牌体系（颜色/排版/间距/圆角/阴影/密度、明暗主题资源组织、集中管理规则与自动验证）
- 通用基础组件清单与实现
- 16 个 PEP 领域组件的规格（职责/非职责、输入 ViewModel、输出 Command、状态、错误码映射、虚拟化、分类、可访问性、最小测试）
- 第一版九个页面的组件映射与实现
- 现成 / 自研 / 第三方候选决策表
- 可运行 Component Gallery（只读假数据）
- ViewModel 与状态转换自动测试
- 架构缺口登记

**明确不在范围**

- 2D/3D Viewer、Workflow 节点画布、Runtime、Studio、派生子产品界面
- 正式 Workbench 产品实现
- 技术栈决定（OD-PEP-01 仍开放）
- 视觉规范冻结
- 第三方依赖引入

## 3. 架构边界（约束）

1. PEP Workbench 是 PEP 母产品的图形界面本体。
2. Workbench 只调用已批准的 Forge Application API/DTO；不直接访问 File Store、数据库、Catalog 文件、Domain 私有类型或 Runtime。
3. UI 不重新实现 Validator、Resolver、Materializer 或 Pipeline 业务规则。
4. Product Designer 是产品定义与能力组合界面，不是工业视觉节点编辑器。
5. 不引入 2D/3D Viewer、Workflow 画布、Runtime、Studio 或派生子产品界面。
6. 不修改现有契约、Decision Record、Golden、Error Registry、PEP2 代码或根解决方案。
7. Spike 使用独立项目/解决方案，不接入产品主构建。
8. 不安装或引入第三方 UI 依赖。
9. 重点是组件职责、状态、边界、可测试性与实际运行效果，不追究 Markdown 排版。

### 3.1 关于边界 6 与 7 的实现取舍

Spike **不对 `pep-dotnet` 取 `ProjectReference`**。若取引用，Spike 就进入了产品构建图，与边界 7 冲突。

代价是 `Contracts/ForgeContractMirror.cs` 重新声明了一份**窄化镜像**：只含 UI 能合法消费的字段，摘要保持为不透明字符串，无行为、无业务规则。正式 Workbench 用 `ProjectReference` + 适配器替换该文件即可，`IForgeGateway` 以下的代码不需要改动。

该取舍是刻意的，提请 Reviewer 确认是否接受；替代方案是允许 Spike 引用 `QiVision.Pep.Contracts` 并接受构建图耦合。

## 4. 写集

```yaml
write_set:
  - spikes/pep-workbench-ui/**
  - docs/pep/drafts/QiVision_PEP_Workbench_UI组件体系_v0.1.md
  - docs/work-items/WI-PEP-WORKBENCH-UI-SPIKE-001.md
read_only:
  - docs/pep/**            # 契约与 Workbench 设计，仅阅读
  - docs/pep/examples/**   # 演示数据来源，逐字转录
  - pep-dotnet/contracts/registries/error-registry.json   # 测试只读取，用于错误码全量对齐
protected:                  # 本工作项未修改，也不得修改
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - cmake/**
  - ci/**
  - contracts/**
  - decisions/**
  - pep-dotnet/**
  - docs/pep/*.md
```

`out/` 下的构建产物、渲染 PNG 与 evidence.log 属 `.gitignore` 覆盖的可重生成产物，不进入提交。

## 5. 交付物

| # | 交付物 | 位置 |
|---|---|---|
| 1 | UI 组件体系文档 | `docs/pep/drafts/QiVision_PEP_Workbench_UI组件体系_v0.1.md` |
| 2 | 页面—组件映射表 | 同上 §6 |
| 3 | 通用 / PEP 专属 / 未来组件分类 | 同上 §7 |
| 4 | 现成 / 自研 / 第三方候选决策表 | 同上 §8 |
| 5 | 可运行 Component Gallery Spike | `spikes/pep-workbench-ui/` |
| 6 | ViewModel 与状态测试 | `spikes/pep-workbench-ui/tests/QiVision.Pep.WorkbenchUi.Tests/` |
| 7 | 构建和测试结果 | 同上 §10；原始日志 `out/pep-workbench-ui-spike/evidence.log` |
| 8 | 实际发现的架构缺口 | 同上 §11（8 项契约缺口 + 2 项自身待办） |
| 9 | 仍需批准才能进入正式 Workbench 的内容 | 同上 §12 |

## 6. 测试与验收命令

```bash
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\spikes\pep-workbench-ui\build.ps1 -Configuration Release -RunTests -RunRenderSelfTest
```

## 7. 验收标准与实际结果

| 验收项 | 标准 | 结果 |
|---|---|---|
| Release 构建 | 零警告零错误 | **PASS**：0 警告 0 错误（`TreatWarningsAsErrors` 生效） |
| ViewModel / 状态转换测试 | 全通过，退出码 0 | **PASS**：25 / 25 |
| 离屏渲染自检 | 全部页面在两套主题下成功栅格化 | **PASS**：22 / 22 页（11 页 × 2 主题） |
| Gallery 九项演示要求 | 逐项可见 | **PASS**（第 9 项键盘导航见下方 NOT_VERIFIED） |
| MVVM 边界 | View 不持有业务规则；ViewModel 可无 WPF 构造 | **PASS**：Core 目标 `net10.0`，全部测试无 WPF 运行 |
| UI DTO / Adapter | 不把公共 Application DTO 膨胀为可变 UI 状态 | **PASS**：`UiModels` 全部不可变；可变行状态只在 ViewModel 包装器上 |
| CancellationToken | 网关每个方法均接受 | **PASS** |
| 异步命令不阻塞 UI 线程 | 无 `.Wait()` / `.Result` | **PASS**：`async_command_is_single_flight_and_cancellation_is_not_a_fault` |
| 后台回调切回 Dispatcher | 全部状态写入经 `IUiDispatcher` | **PASS**：`all_status_writes_are_marshalled_to_the_dispatcher` |
| 长列表虚拟化 | 样式层启用三项设置 | **部分**：设置就位并渲染通过；**实际生效未测量**（NOT_VERIFIED） |
| 演示数据可重复 | 两个实例产出一致 | **PASS**：`demonstration_data_is_reproducible_across_instances` |
| 无第三方依赖 | 零 `PackageReference` | **PASS** |
| 设计值集中管理 | 无散落硬编码 | **部分**：颜色与明暗键集合已由测试守住；间距/字号仅靠评审（OD-UI-02） |

### 7.1 NOT_VERIFIED

不得当作已通过：真实显示器上的视觉效果；交互行为（命中测试、悬停、滚动）；**键盘导航与焦点可见性的实际表现**；**虚拟化实际生效**；大列表性能预算；屏幕阅读器可访问性；高对比度与色觉障碍适配。

离屏栅格化证明视觉树构建、资源解析、模板应用、绑定取值与布局完成，**不证明**上述任何一项。详见组件体系文档 §10.2。

## 8. 发现的架构缺口

8 项契约缺口（GAP-UI-01 ~ 08）与 2 项 Spike 自身待办（OD-UI-01、OD-UI-02），逐项记录在组件体系文档 §11。其中影响最大的三项：

- **GAP-UI-05**：已批准投影没有“按现场 Manifest 定位符反查 Build Record”的查询，而该页是第一版必须的九个页面之一——**目前无法在正式实现中建立**。
- **GAP-UI-02**：Workbench 线框七行 vs 契约九 stage，分组规则未批准。
- **GAP-UI-06**：Analysis 结果不携带输入摘要，UI 无法按契约 §4.2 判定分析结果陈旧。

上述均**不由本 Spike 修改契约解决**：契约写集受保护，需要单独的 Work Item 与批准。

## 8.1 基线推进说明

本工作项开始时 main 位于 `26115f0`。工作期间并行工作项把 main 推进到 `df30c5c`（PEP2 Materializer / Provenance / Stores / Integration）。本工作项已重基到 `df30c5c` 并在该基线上重新完成构建、测试与渲染验证。

重基前已逐项核对 §8 的缺口在新基线上是否仍然成立：

| 检查 | 结果 |
|---|---|
| `Directory.Build.props` / `global.json` / `error-registry.json` | 未变化 |
| `ForgeApi.cs`（`GetBuildRecordAsync`、`ValidationFinding`、`ResolutionResult`） | 未变化 → GAP-UI-01 / 03 / 04 / 06 仍成立 |
| `DerivationOperationSnapshot` | 仍无 `Error` 字段 → GAP-UI-07 仍成立 |
| `Operations.cs` 的新增内容 | `OwnerFence`、`OwnerLeaseObservation`、`RecoveryAttestation` 系列，均为租约与恢复设施，非 UI 面 |

写集无重叠：本工作项只新增 `spikes/pep-workbench-ui/**` 与两个新文档，并行工作项只改动 `pep-dotnet/**`、`QiVisionPlatform.sln` 与既有文档。

## 9. 审查提示

建议 Reviewer 优先审查以下几处，它们承载了本 Spike 的主要架构主张：

| 关注点 | 文件 |
|---|---|
| UI 与引擎唯一接缝是否守住 | `src/QiVision.Pep.WorkbenchUi.Core/Gateway/IForgeGateway.cs` |
| 错误码→呈现映射是否只依据 code/category | `src/QiVision.Pep.WorkbenchUi.Core/Presentation/UiErrorPresenter.cs` |
| 八类状态 + 两正交修饰是否自洽 | `src/QiVision.Pep.WorkbenchUi.Core/Presentation/UiSurfaceState.cs` |
| Dispatcher 编组是否有旁路 | `src/QiVision.Pep.WorkbenchUi.Core/ViewModels/PageViewModel.cs` |
| 九 stage → 七行映射的溯源 | `src/QiVision.Pep.WorkbenchUi.Core/UiModels/PipelineStageMap.cs` |
| Mock 是否越界重实现 Resolver | `src/QiVision.Pep.WorkbenchUi.Core/Gateway/MockForgeGateway.cs` + `MockFixtures.cs`（**已按 P1-01 修复**：`ResolveAsync` 只按场景返回预计算的 `ResolutionOutcome`，不做闭包遍历、不评估 `excludes`、不投影 Plan） |
| 并发加载所有权 | `src/QiVision.Pep.WorkbenchUi.Core/ViewModels/PageViewModel.cs`（**已按 P1-02 修复**：单调 generation + 原子安装；Loading/成功/异常三条写入路径全部经 `PublishIfCurrent` 校验所有权） |
| 令牌集中化与主题切换 | `src/QiVision.Pep.WorkbenchUi.Gallery/Themes/`、`ThemeManager.cs` |
| 渲染证据的诚实性 | `src/QiVision.Pep.WorkbenchUi.Gallery/RenderSelfTest.cs` 的 XML 注释明确写了它不能证明什么 |

## 10. 复审结论与收口

### 10.1 复审结论

| 项 | 结果 |
|---|---|
| P1-01 Mock 越界重实现 F-RESOLVER | **CLOSED**（`fc0d837`）：`ResolveAsync` 只按场景返回预计算的 `ResolutionOutcome`；输入摘要作为 Spike 回声被接受，正式实现必须消费引擎返回值 |
| P1-02 并发加载所有权竞争 | **CLOSED**（`fc0d837` + `d0646a7`）：单调 generation + 原子安装；代次检查已进入真正的 UI Dispatcher 回调，旧 Loading、旧成功结果与旧异常都不能覆盖新请求 |
| 回归测试有效性 | 两项修复的回归测试均已验证**能在旧实现上稳定失败**，非装饰性测试 |
| 新增 P0/P1 | 无 |

Reviewer 独立复跑：Release 0 警告 / 0 错误、25 / 25 测试、22 / 22 离屏渲染。

**Reviewer 的 `PASS` 不是人类批准**（仓库规则：`AGENTS.md` §契约与架构批准记录）。本工作项没有创建 Decision Record，也没有修改任何既有批准状态。

### 10.2 合并身份

合并到本地 `main` 的身份**仅为**「Workbench UI 架构与组件可行性 Spike 证据」。它**不代表**：正式 Workbench 产品实现、视觉规范冻结、OD-PEP-01 技术栈决定，也**不解锁** PEP-3 / PEP-4。

### 10.3 保留项（不再要求本 Spike 修复）

键盘导航与焦点可见性的实际表现、虚拟化实际生效、真实显示器上的显示效果，以及 **GAP-UI-05**（现场版本反查所需的查询契约），继续保留为后续正式工作。视觉风格优化应作为合并后的独立 UX 任务，不回流本 Spike。

按仓库规则，隔离 Spike 在回答其既定技术问题后即收口，不通过反复评审打磨成产品代码。未解决的生产要求见组件体系文档 §11 与 §12，应转为正式 Work Item。

本工作项**已合并到本地 `main`，未推送，未修改任何既有批准状态**。
