# WI-PEP4-WORKBENCH-001 — 正式 QiVision PEP Workbench 第一版

| 项目 | 内容 |
|---|---|
| 状态 | **Codex P1 修复与回归完成；按用户角色合并指令合入本地 main，未推送** |
| 授权 | [DR-PEP-009](../../decisions/DR-PEP-009.md) 候选 4/5；范围以 [WI-PEP4-START-CLOSURE-001](./WI-PEP4-START-CLOSURE-001.md) §4 (PEP4-C) 为准 |
| Builder | Claude |
| Reviewer | Codex（交叉审查；Builder 不得自评 PASS） |
| P1 修复 | Codex；Claude 额度不足，未取得独立有限复审，不得伪称 Reviewer PASS |
| 基线 | `main@8025a9de69679cbeca594878cea939e2531e7f03` |
| 分支 | 原实现 `claude/pep4-workbench-001@90ad7d2`；P1 修复 `codex/pep4-workbench-fixes-001`（均仅本地） |
| 依赖 | PEP4-A 正式 ForgeHost 与 21 项 `IForgeApplication` 公共 API（已合入基线） |

## 1. 范围

实现 PEP 母产品的正式图形界面。它在同进程内组合唯一正式 `ForgeHost`，只通过
`IForgeApplication` 工作，不接触 Store、F-* 模块、目录布局或 Spike。

已合入的 Workbench UI Spike 只作为视觉与工程证据来源，被**选择性迁移**：产品项目不引用
`spikes/**`，不保留 Spike 命名空间、Mock Gateway 或其测试场景。

## 2. 写集

### write_set

- `pep-dotnet/src/QiVision.Pep.Workbench/**`
- `pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/**`
- `docs/work-items/WI-PEP4-WORKBENCH-001.md`

### read_only

- `pep-dotnet/contracts/**`、`pep-dotnet/src/QiVision.Pep.Application/**` 及其依赖模块
- `spikes/pep-workbench-ui/**`（只读取，作为迁移来源）
- `decisions/**`

### protected（本工作项未修改）

`QiVisionPlatform.sln`、`Directory.Build.props`、`pep-dotnet/contracts/**`、
`PepIdentityProjection`、`CanonicalJson`、Projection Registry、Error Registry、Golden/fixtures/
已批准 Schema、ForgeApi 公共 DTO/API、ForgeHost、F-* 模块与 Storage 实现、`decisions/**`、
`spikes/**`。

## 3. 契约快照

| 契约面 | 快照 |
|---|---|
| Application API | `IForgeApplication` 21 项操作（`pep-dotnet/src/QiVision.Pep.Contracts/Application/ForgeApi.cs`） |
| 组合根 | `QiVision.Pep.Application.ForgeHost` / `ForgeHostOptions` |
| 错误词汇 | `pep-dotnet/contracts/registries/error-registry.json`（36 条） |
| Derivation Stage | `DerivationStage` 九项：Initialize → Validate → Resolve → Materialize → Build → Conformance → Package → SealCandidate → FinalizeRecord |
| Finding severity | `ValidationSeverity { Error, Warning }` |
| 定位符文法 | `build_record_id` · `pep://build-records/…` · `candidate_id` · `distribution_id` · `publication_id` |

## 4. 依赖纪律

正式 Workbench 项目**只有一条** `ProjectReference`：`QiVision.Pep.Application`。
Contracts / Domain 类型经其公共面传递引入。

禁止且经机器验证不存在：`QiVision.Pep.Storage`、`Catalog`、`Pipeline`、`Publish`、`Package`、
`Provenance`、`Materializer`、`Validator`、`Resolver`、`MockBuildExecutor`、`MockBuildRunner`、
`Conformance`、`WorkbenchUi`（Spike）。

验证方式是读取**已编译产品程序集自身的元数据**：`AssemblyReferences` 与 `TypeReferences`
（TypeRef 覆盖方法体中触及的类型，依赖无法藏在实现细节里）。

唯一 Gateway：`WorkbenchForgeGateway : IWorkbenchGateway`，21 个成员一一对应 21 项 Application
操作，只做调用、取消、结果投影与错误状态映射。View / ViewModel 不接触 Store、模块、路径或 Mock。

## 5. 页面与 Gateway 操作映射

| # | 页面 | 使用的 `IForgeApplication` 操作 |
|---|---|---|
| 1 | Home / Dashboard | `ListDefinitions`、`GetCatalogSnapshot`、`ListDistributions` |
| 2 | Product Catalog | `ListDefinitions`（含游标续读） |
| 3 | Product Designer | `OpenDefinition`、`GetCatalogSnapshot`、`ValidateDefinition`、`ResolveDefinition`、`SaveDefinition`、`CreateDefinition` |
| 4 | Capability Browser | `ListAssets`（游标全枚举）、`GetAsset` |
| 5 | Dependency / Conflict Viewer | 渲染会话内 `ResolutionResult`（Plan 投影字段 + MinimalConflictSet），不再调用求解 |
| 6 | Build / Test Pipeline | `StartDerivation`、`GetOperation`、`GetOperationEvents`、`CancelDerivation`、`GetBuildRecord`、`ListOperationArtifacts` |
| 7 | Packaging / Signing / Publishing | `GetCandidate`、`PreviewManifest`、`PublishCandidate`、`GetPublishOperation` |
| 8 | Release Center | `ListDistributions`（含游标续读） |
| 9 | Build Record / Provenance Lookup | `LookupProvenance`（五类定位符）、类型化 `BuildRecordView` |
| 10 | 组件诊断（开发功能） | 无 API 调用；导航栏标注“开发”徽章，不冒充业务页 |

21 项操作全部被覆盖：其余 `GetOperationEvents(OperationKind.Publish)` 复用同一 Gateway 成员。

## 6. 从 Spike 的选择性迁移

### 已迁移（进入产品自有命名空间与资源文件，逐项重新实现）

| 内容 | 去向 |
|---|---|
| Light/Dark 令牌体系（含两次经证据修正的 tertiary 取值） | `Themes/Tokens.Light.xaml` · `Tokens.Dark.xaml` |
| WCAG 对比度机器门与受控变异 | Conformance `used_foreground_background_pairs_clear_wcag_contrast_in_both_themes` |
| StatusBadge 颜色 + 形状双编码 | `Controls/PrimitiveControls.cs` · `Themes/Controls.Workbench.xaml` |
| 声明式 KeyboardAudit（`IsRequired` / `DeclaresNoActions`） | `Controls/KeyboardAudit.cs` |
| PageHost 内真实 `TraversalRequest` 键盘遍历 + 两个负向控制 | `RenderGates.cs` |
| 1000 项列表虚拟化实测 | `RenderGates.cs` + `Themes/Controls.Data.xaml` |
| 八状态宿主 / Loading / Empty / Error / Conflict / Stale 呈现 | `Presentation/SurfaceState.cs` · `SurfaceStateHost` |
| 视觉组件样式（按钮、字段、列表、卡片、排版、度量） | `Themes/*.xaml` |
| 加载世代所有权与 Dispatcher 回调竞态修复（fc0d837 / d0646a7 的结论） | `ViewModels/PageViewModel.cs` |

### 明确拒绝（不迁移）

| 内容 | 理由 |
|---|---|
| `MockForgeGateway` / `MockFixtures` / `MockOperation` | 正式产品只有一个真实 Gateway |
| `ForgeContractMirror`（Spike 的 DTO 镜像） | 第二套 Forge API 面，正式产品直接用公共契约 DTO |
| `PipelineStageMap` 七行分组 | DR-PEP-009 候选 2 裁定：九行显示九个契约 stage |
| `FindBuildRecordByLocatorAsync`（Spike GAP-UI-05 私有形状） | PEP4-A 已提供正式 `LookupProvenanceAsync` |
| `ResolutionOutcome.InputSemanticDigest`（Spike GAP-UI-06 增补） | 已进入正式 `ValidationResult` / `ResolutionResult` |
| Spike 的 `UiSurfaceState`（Warning/Invalid/Failed 命名）与 `ToValidationStatus` 全 Error 假设 | 正式状态集为 Loading/Ready/Empty/ValidationError/Conflict/ExecutionError/Offline/Stale；severity 来自公共字段 |
| `ComponentGalleryViewModel` / `GalleryPages` / Spike 场景枚举 | 属于 Spike 演示，不是产品页面 |
| 整目录复制、Spike 命名空间、`.spike-root` 定位 | 违反“不得引用 Spike”边界 |

## 7. 状态与错误语义

八类互斥呈现状态：`Loading` `Ready` `Empty` `ValidationError` `Conflict` `ExecutionError`
`Offline` `Stale`。ReadOnly 与 Disabled 是 `SurfaceStatus` 上的正交布尔修饰，不是第九、第十个状态。

- 错误分支只读 `PepError.Code` / `Category` / `Retryability`，从不读 `Message` 文本；
- 未知 code / 越界 category / 越界 retryability → `ExecutionError` + 无重试，原始 code 逐字显示；
- Retry 可用性 1:1 投影自 `retryability`；`never` 永不出现重试；
- `ValidationFinding.Severity` 是 Error/Warning 的唯一来源；未定义值保守当作 Error；
- 仅有 Warning 的校验结果保持 `Ready` 并逐条展示，不阻塞后续动作；
- Catalog Snapshot 失配（`PEP.RESOLVER.INPUT_INTEGRITY`）表现为 `Stale` + 需重载后重试，
  页面**不隐式获取 current 快照**、不自动重算。

## 8. 异步与生命周期

- 所有页面加载接受 `CancellationToken`；世代号与取消源在同一临界区内领取与安装；
- 状态写入的编组、世代校验与写入是**同一个 Dispatcher 回调**，旧回调无法重绘新世代；
- Pipeline 附着同样按世代隔离：重新附着后旧轮询无法写入；
- Host `Stop` 后仍可提交与查询（持久模型权威，下次启动的恢复扫描接管），仅 `Dispose` 后 Gateway 报 `Offline`；
- 关闭协议：先对本会话的活动派生**持久化取消请求**（有界等待），再停止轮询、再有界停止并释放宿主；
  窗口关闭从不被表述为 Operation 成功或已取消；
- 后台异常只投影为页面状态，不终止 UI 更新循环。

## 9. Operation 历史

DR-PEP-009 §3 的已知延后项。Workbench **不建私有历史台账**、不扫描 Store 或目录。
会话内 `WorkbenchSession.KnownOperations` 只记录：(a) 本会话发起的 Operation；
(b) 用户显式输入的 Operation ID。进程结束即消失。

产品程序集经机器验证不引用任何目录枚举 API（`Directory`/`DirectoryInfo` 的
`EnumerateFiles`/`GetFiles`/`EnumerateDirectories`/`GetDirectories`/`EnumerateFileSystemEntries`）。

## 10. 测试命令

```bash
dotnet build pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/QiVision.Pep.Workbench.Conformance.csproj -c Release
```

```bash
dotnet run --project pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/QiVision.Pep.Workbench.Conformance.csproj -c Release --no-build
```

回归（未受影响，仍应 8/8）：

```bash
dotnet run --project pep-dotnet/tests/QiVision.Pep.Application.Conformance/QiVision.Pep.Application.Conformance.csproj -c Release
```

手工渲染门（可选，只读，对真实 root 安全）：

```bash
dotnet run --project pep-dotnet/src/QiVision.Pep.Workbench/QiVision.Pep.Workbench.csproj -c Release -- --render-gates ./evidence --root <forge-root>
```

## 11. Conformance 场景 ↔ 批准清单对照

| 批准清单条目 | Conformance 场景 |
|---|---|
| 1 引用图无 Store/F-*/Spike/Mock | `workbench_reference_graph_has_no_store_module_or_spike` |
| 2 Gateway 操作一一对应 API | `gateway_operations_map_one_to_one_onto_the_application_api` |
| 3 输入摘要变化显示 Stale 且不自动重算 | `saving_a_new_revision_makes_prior_analysis_stale_without_recomputing` |
| 4 只显示 Resolver 的 MinimalConflictSet | `conflict_view_shows_only_the_resolver_minimal_conflict_set` |
| 5 Error/Warning 由 Severity 字段决定 | `validation_severity_comes_from_the_contract_field_not_the_text` |
| 6 未知错误码保守降级 | `unknown_error_code_degrades_conservatively` |
| 7 Retryability 决定 Retry 是否出现 | `retryability_alone_decides_whether_retry_is_offered` |
| 8 三个重叠异步加载只有最新世代写 UI | `three_overlapping_loads_only_the_newest_publishes_status` |
| 9 旧 Dispatcher 回调不能重绘新状态 | `stale_dispatcher_callback_cannot_repaint_a_newer_generation` |
| 10 Host Stop→Start 后可处理新工作 | `host_stop_then_start_still_processes_new_work` |
| 11 九个 Stage 完整无重复 | `pipeline_shows_all_nine_contract_stages_exactly_once` |
| 12 构建成功不自动触发 Publish | `successful_build_does_not_publish` |
| 13 Publish 来自显式用户命令 | `publish_happens_only_on_the_explicit_user_command` |
| 14 身份在刷新与 Host 重启后不变 | `identities_are_stable_across_page_reload_and_host_restart` |
| 15 双主题真实组合通过 WCAG 门 | `used_foreground_background_pairs_clear_wcag_contrast_in_both_themes` |
| 16 标记控件键盘可达 / 零操作页显式标记 | `render_virtualization_and_keyboard_gates_pass_with_negative_controls` |
| 17 1000 项列表容器数量有界 | 同上（`virtualization CapabilityBrowser/ListBox` 行） |
| 18 禁用/Focusable 退化时负向控制必须失败 | 同上（两个 negative-control 行） |
| 19 Operation 历史不经 Store/目录扫描 | `operation_history_is_never_reconstructed_by_scanning` |
| 20 构建与测试 0 warning / 0 error | 由第 10 节构建命令输出直接给出（非自指测试） |
| 21 取消请求具备稳定幂等身份并到达 Pipeline | `cancel_request_is_idempotent_and_reaches_pipeline` |
| 22 重新附着后旧事件不能污染新游标/去重集 | `reattach_rejects_delayed_events_before_cursor_mutation` |

附加场景（超出清单）：`eight_states_are_exclusive_and_modifiers_are_orthogonal`、
`offline_is_reported_from_host_availability_not_from_a_message`、
`catalog_snapshot_mismatch_presents_as_stale_and_never_refetches_current`、
`all_status_writes_are_marshalled_to_the_dispatcher`、
`event_stream_is_deduplicated_and_the_cursor_is_monotonic`、
`provenance_lookup_accepts_five_locators_and_fails_decidably`、
`both_theme_dictionaries_declare_the_same_keys_and_hold_no_stray_literals`。

## 12. 验收结果

| 项 | 结果 |
|---|---|
| Workbench Conformance | **26 / 26 PASS** |
| Application Conformance（回归） | **8 / 8 PASS** |
| 构建警告 / 错误 | **0 / 0**（Release，清空 obj+bin 后重建） |
| 渲染 | 10 页 × 2 主题 = 20 张 PNG，全部完成布局与栅格化 |
| 虚拟化实测 | 1003 项列表：顶部实体化 18 个容器、滚动到中部 17 个（上界 200） |
| 键盘门 | 10 页全部通过；2 个负向控制均确实失败（断开 PageHost / 退化一个已标记控件） |

## 13. 未验证项（NOT_VERIFIED）

- 真实显示器上的观感（DPI、ClearType、GPU 合成与离屏渲染不同）；
- 读屏软件的朗读顺序与语义（本次只验证 `AutomationProperties.Name` 存在与键盘遍历）；
- 指针交互、命中测试、悬停与真实硬件滚动手感；
- 真实输入下的渲染/滚动性能（无已批准性能预算，未测量）；
- 条件启用的命令按钮（`打开`、`检视`、`显式发布`、`反查`、`附着`、`请求取消`）的键盘可达性：
  它们只在特定域状态下启用，自动门要求 `IsEnabled`，因此未纳入声明集合。其样式与 Tab 顺序
  与已验证控件同源，但**未经自动门证明**；
- **视觉风格仍是候选，未冻结**（WI-PEP4-START-CLOSURE-001 §6）。

## 14. 发现的公共契约缺口

| 编号 | 缺口 | 影响与本次处置 |
|---|---|---|
| GAP-WB-01 | Operation 历史枚举缺失 | 已知延后项（DR-PEP-009 §3）。已按批准停用历史列表功能：只显示会话已知与用户显式输入的 Operation，未私建台账、未扫描 Store。 |
| GAP-WB-02 | `PublishOperation` 无法按 Candidate/ReleaseKey 反查 | 发布页刷新状态依赖本会话持有的 `PublishOperationId`；进程重启后无法重新观察该 Publish Operation（binding 仍可经 `ListDistributions` 观察）。已登记，未私建替代查询。 |
| GAP-WB-03 | Catalog 无“能力属于哪个 Platform Release”的公共投影 | Capability Browser 只能按 kind 平铺枚举资产身份，无法按精确 Release 过滤。已登记，未自行解析 Release 资产内部结构。 |
| GAP-WB-04 | Plan 投影无类型化只读视图 | 依赖/冲突页读取公共 `plan-core` 投影文档的 `resolved_capabilities` 字段（公共 Schema 字段读取，非私有类型解析）。若后续提供类型化 Plan 视图应替换。 |

上述缺口均只登记并停用受影响功能，未私建替代 DTO、未复制算法、未修改公共契约。

## 15. Codex P1 修复记录

| Finding | 原失败 | 修复与回归 |
|---|---|---|
| RV-PEP4C-P1-01 | Gateway 以空 `idempotency_key` 调用取消，公共 Pipeline 必然返回 `PEP.PIPELINE.INVALID_REQUEST` | 按 `OperationId` 生成稳定 `wb-cancel-<guid>`；真实文件 Host 在 Processor 未启动的可控窗口中证明首次取消 durable accepted、重放返回首次快照。 |
| RV-PEP4C-P1-02 | 旧附着的迟到事件在世代检查前写入新 Operation 的游标与去重集 | 游标、去重集与 attach generation 在同一 `_eventGate` 下判定和更新；A→B 后注入 A 的高序号唯一事件，游标、去重计数与日志逐项零变化。 |
| RV-PEP4C-P1-03 | Conformance 在测试 STA 中创建 WPF `Application`，线程退出导致进程在渲染场景前终止 | 渲染改由正式 Workbench `--render-gates` 应用模式在隔离子进程执行；父套件验证退出码、机器日志、20 张 PNG、10 页键盘门、虚拟化门与两个负向控制，最终正常输出 `RESULT 26/26 PASS`。 |

事件重放场景同时改为以终态 Operation 的 `NextEventSequence - 1` 等待完整 durable event stream，
不再用“终态且已有一条日志”作为错误的完成判据。

## 16. Finding 分级

| 级别 | 数量 | 说明 |
|---|---|---|
| P0 | 0 | 无 |
| P1 | 0 open（实现自检） | RV-PEP4C-P1-01～03 均有旧行为敏感回归并随 Workbench `26/26` 与 PEP4-D 通过；无独立有限复审，按用户明确角色合并指令记录。 |
| P2 | 4 | GAP-WB-01～04（全部为公共契约缺口登记，非本工作项实现缺陷）；另见第 13 节 NOT_VERIFIED 清单中条件启用按钮的门覆盖限制。 |

## 17. 写集审计

相对授权基线仍为新增文件 46 个（`src` 42、`tests` 3、Work Item 1），未修改任何基线既有文件。

```
pep-dotnet/src/QiVision.Pep.Workbench/**            42 files
pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/** 3 files
docs/work-items/WI-PEP4-WORKBENCH-001.md            1 file (本文件)
```

`QiVisionPlatform.sln`、`Directory.Build.props`、`contracts/**`、`decisions/**`、`spikes/**`、
既有 `src/**` 与 `tests/**` 均未改动。正式项目未加入根解决方案（根 sln 属 Integrator 写集）。

后续由 Integrator 在 PEP4-D 将正式项目加入根解决方案，并以 `--no-ff` merge `a41bb5c` 合入本地
main。该合并不代表视觉风格冻结，也不解锁 PEP-5。
