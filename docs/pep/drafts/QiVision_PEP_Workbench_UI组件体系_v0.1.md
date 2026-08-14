# QiVision PEP Workbench UI 组件体系

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_PEP_Workbench_UI组件体系_v0.1`（草案，位于 `docs/pep/drafts/`） |
| 状态 | **候选草案，未批准**。本文不修改任何已批准契约、Decision Record、Golden 或 Error Registry；不构成 OD-PEP-01 的技术栈决定 |
| 目的 | 为 PEP Workbench 定义可长期迭代的 UI 组件体系：设计令牌、通用组件、PEP 领域组件、页面映射、自研/现成/第三方决策 |
| 证据 | 隔离 Spike `spikes/pep-workbench-ui/`；构建、测试与离屏渲染结果见 §10 |
| 上游 | [PEP 产品功能与 Workbench 设计](../QiVision_PEP_产品功能与Workbench设计_v0.1.md)、[PEP Application Contract 最小候选](../QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md)、[Forge 引擎模块与接口](../QiVision_Forge_引擎模块与接口_v0.1.md) |
| 非范围 | 不冻结视觉规范、不选定第三方依赖、不定义 2D/3D Viewer、不定义 Workflow 节点画布、不定义 Runtime/Studio 界面 |

---

## 1. 边界与前提

本文只描述 **PEP Workbench**——PEP 母产品的图形界面本体。以下边界是本文所有内容的前提，任何组件设计不得违反：

1. Workbench 只调用已批准的 **Forge Application API/DTO**。不直接访问 File Store、数据库、Catalog 文件、Domain 私有类型或 Runtime。
2. UI **不重新实现** Validator、Resolver、Materializer 或 Pipeline 的业务规则。校验结果、求解结果、冲突集、终态一律来自引擎。
3. Product Designer 是**产品定义与能力组合界面**，不是工业视觉节点编辑器。
4. 本轮不引入 2D/3D Viewer、Workflow 节点画布、Runtime、Studio 或派生子产品界面。
5. 本轮只使用 .NET/WPF 原生能力，不引入任何第三方 UI 依赖（第三方候选调研见 §8，仅作记录）。

Spike 中 `IForgeGateway` 是 UI 与引擎之间**唯一**的接缝（`spikes/pep-workbench-ui/src/QiVision.Pep.WorkbenchUi.Core/Gateway/IForgeGateway.cs`）。它的每个方法都返回已适配的 UI 只读模型、都是异步、都接受 `CancellationToken`。正式 Workbench 用一个适配 `IForgeApplication` 的实现替换 Mock 实现即可，不需要改动其下游任何代码。

---

## 2. 基础设计令牌

### 2.1 集中管理规则

**所有设计值必须集中管理，不允许散落硬编码。** 本文把该规则拆成可执行与可验证的三条：

| 规则 | 落地方式 | 是否已自动验证 |
|---|---|---|
| R-TOK-1 颜色字面量只允许出现在两个主题令牌文件中 | `Themes/Tokens.Dark.xaml`、`Themes/Tokens.Light.xaml` | **是**：`no_colour_literal_escapes_the_token_dictionaries` 扫描全部 XAML，命中 `"#RRGGBB"` 即失败 |
| R-TOK-2 明暗两套主题必须声明**完全相同**的键集合 | 两个令牌文件 | **是**：`light_and_dark_token_dictionaries_declare_the_same_keys` 对比 `x:Key` 集合 |
| R-TOK-3 间距、圆角、字号、密度只经命名令牌引用 | `Themes/Metrics.xaml`、`Themes/Typography.xaml` | **否**：当前靠评审。见 §11 未决项 OD-UI-02 |

R-TOK-2 不是洁癖：某个键只存在于一套主题时，用户切换主题的瞬间才会抛出资源找不到的异常，属于典型的“测试期看不见、演示期崩溃”缺陷。

### 2.2 令牌分组

| 组 | 文件 | 是否随主题变化 | 内容 |
|---|---|---|---|
| 颜色 | `Tokens.Dark.xaml` / `Tokens.Light.xaml` | 是 | 背景、边框、文本、强调、状态、交互态；`Color.*` 原色与 `Brush.*` 画刷成对 |
| 阴影 | 同上 | 是 | `Effect.Elevation.Card` / `Effect.Elevation.Dialog`——深色面需要更紧更暗的阴影，不能与浅色共用 |
| 间距/圆角/密度/尺寸/动效 | `Metrics.xaml` | 否 | 4pt 基准间距阶梯、`Thickness.*`、`CornerRadius.*`、行高密度、控件尺寸、焦点环宽度 |
| 字体 | `Typography.xaml` | 否 | UI 字族与等宽字族、字号阶梯、派生文本样式 |

明暗差异只在**颜色与阴影**，节奏（间距、圆角、密度）在两套主题中相同。复制一份节奏意味着两处会各自漂移。

### 2.3 颜色语义

角色而非色相：`Background.Canvas / Surface / SurfaceRaised / SurfaceSunken / Overlay`、`Border.Default / Strong / Focus`、`Text.Primary / Secondary / Tertiary / Disabled / OnAccent`、`Accent.Default / Hover / Pressed / Subtle`、`Status.{Success|Warning|Error|Info|Neutral}` 各带一个 `*Subtle` 背景色、`State.{Disabled|Hover|Selected|ReadOnly}`。

浅色主题不是深色主题的机械反相：状态色相被重新加深，因为深色主题的绿/红在白底上对比度不足。`SurfaceSunken` 在两套主题中都位于 canvas **之下**，凹陷面在两种主题下都读作凹陷。

### 2.4 排版

`Font.Family.Ui`（`Microsoft YaHei UI, Segoe UI, …`）与 `Font.Family.Mono`（`Cascadia Mono, Consolas, …`）分离。

**摘要、ID、路径、发布键、日志行必须使用等宽字族。** 这不是风格偏好：比例字体会让两个不同的 SHA-256 看起来一样，而 Workbench 的核心工作之一就是让 Support Engineer 从现场 Manifest 逐级核对哈希。

字号阶梯 `Micro / Caption / Body / Subtitle / Title / Display`；文本样式只承载字号与字重，颜色留给调用点的令牌引用，同一个样式因此可以用在普通面上也可以用在强调条上。

### 2.5 图标

本轮**不使用图标字体**。所有字形取自 Unicode 几何图形/杂项符号区（`◈ ▤ ▦ ◉ ⚠ ▶ ▣ ◆ ⌕ ◐ ◇ ✓ ✕ ⊘ ▸ ▾ ‹ ↻ ○`），这些码位被 `Microsoft YaHei UI` / `Segoe UI` 覆盖。

这是 Spike 期间实测得出的结论：最初使用 Segoe MDL2 Assets 私有区码位（U+E000–U+F8FF），因字族链未包含该字体而**全部不可见**——图标区呈现为空白且不报错。正式 Workbench 若要采用图标字体，必须显式声明图标字族令牌并验证缺字回退，否则同样的静默失效会再次发生。

---

## 3. 状态模型

### 3.1 八类状态 + 两个正交修饰

任何承载数据的界面在任一时刻处于且仅处于以下八类状态之一：

| # | 状态 | 含义 | 内容是否可见 | 是否允许发起写操作 |
|---|---|---|---|---|
| 1 | `Loading` | 请求在途，且没有可信旧快照 | 否 | 否 |
| 2 | `Empty` | 请求成功，结果集合法地为空。**不是错误** | 否（显示 EmptyState） | 否 |
| 3 | `Ready` | 内容存在且与当前修订一致 | 是 | 是 |
| 4 | `Warning` | 内容可用，但存在必须让用户看到的非阻塞事实 | 是 | 是 |
| 5 | `Invalid` | 校验错误阻断下一步（`category=validation`） | 是 | 否 |
| 6 | `Conflict` | 用户可解的领域冲突（`category=conflict\|publication`） | 是 | 否 |
| 7 | `Stale` | 内容由已不再当前的输入修订计算而来（`category=concurrency`） | **是** | 否 |
| 8 | `Failed` | 执行/完整性/未知失败，内容不可信 | 否 | 否 |

`read-only` 与 `disabled` **不是状态，是与八类状态正交的修饰**。这是本文的一项明确设计决定：一个只读面板同样可以处于 `Conflict`；把只读做成第九种状态会导致“只读的冲突面板”无法表达，实现者只能在两者间二选一，从而丢失信息。

`Stale` 保持内容可见而 `Failed` 隐藏内容，同样是刻意的：操作者需要看到上一次求解产出了什么才能判断如何修改；而一次失败的读取没有任何可信内容可展示。

### 3.2 单一实现

八类状态由**一个**可复用控件实现——`SurfaceStateHost`（`Controls/PrimitiveControls.cs` + `Themes/Controls.Custom.xaml`）。页面把自己的 `SurfaceStatus` 和正常内容交给它，由它决定用户看到什么：

- `Loading` → LoadingState，隐藏内容
- `Empty` → EmptyState，隐藏内容
- `Failed` → ErrorBanner，隐藏内容
- `Warning / Invalid / Conflict / Stale` → ErrorBanner **置于内容之上**，内容保持可见
- `Ready` → 内容

页面因此**无法忘记**处理 Loading，也无法各自发明一套空状态视觉。

### 3.3 错误码映射

`UiErrorPresenter` 是结构化错误变成呈现决定的唯一位置，遵守四条规则：

1. 分支只依据 `category` / `code`，**永不依据 message 文本**（Application Contract §3.3：不得通过异常文本猜测业务分支）。
2. 重试可供性由 `retryability` 投影：`never → 不显示重试按钮`、`same_request → 重试`、`new_operation → 新建 Operation`、`after_external_change → 重新加载后重试`。UI 不提供契约禁止的重试路径。
3. **未知错误码不是崩溃也不是猜测**：降级为 `Failed`、保留原始 code 可见、按类别取保守可供性。这是 Workbench 对 Error Registry 追加式增长保持前向兼容的方式。
4. message 原样透传。Workbench“只做可视化，不改写语义”。

按类别的默认映射，以及四项覆盖（覆盖表刻意保持极小，每一条都是“类别默认会误导操作者”的断言）：

| 稳定 code | 类别 | 呈现状态 | 理由 |
|---|---|---|---|
| `PEP.DEFINITION.REVISION_CONFLICT` | concurrency | `Stale` | 他人移动了源修订；屏幕上的内容仍可读，应保留并标注，而非丢弃 |
| `PEP.DEFINITION.NOT_FOUND` | not_found | `Failed` | 打开中的定义已消失，没有可展示内容 |
| `PEP.RESOLVER.UNSATISFIABLE` | conflict | `Conflict` | 这正是 ConflictViewer 存在的理由：用户可解，不是引擎故障 |
| `PEP.PUBLICATION.RELEASE_KEY_CONFLICT` | publication | `Conflict` | 发布层的用户可解冲突 |

`every_registered_error_code_maps_without_guessing` 直接读取 `pep-dotnet/contracts/registries/error-registry.json`（只读），断言注册表中**每一个** code 都能映射出确定状态与可供性，且 `retryability=never` 的条目绝不产生重试按钮。注册表增长时该测试即为回归闸门。

---

## 4. 通用基础组件

“通用”指不含 PEP 产品语义、可原样用于任何 QiVision 桌面应用的组件。

| 组件 | 职责 | 实现方式 | 键盘/可访问性 |
|---|---|---|---|
| `AppShell` | 导航 + 内容 + 状态条的整体骨架；持有主题与密度 | `MainWindow.xaml` + `ShellViewModel` | `Ctrl+1..9` 跳转、`Ctrl+B` 折叠导航、`Ctrl+D` 切换主题、`F5` 重载 |
| `NavigationRail` | 页面清单、当前页高亮、折叠态 | `ItemsControl` + `Button.Subtle` + 引用相等触发器 | Tab 顺序连续；折叠态保留 `AutomationProperties.Name` 与 ToolTip |
| `CommandBar` | 页面级动作聚合槽 | `PageHeader.Commands` 内容槽 | 按钮全部可 Tab；禁用态不获焦 |
| `PageHeader` | 标题、副标题、当前状态徽章、只读徽章、命令槽 | `PageHeader` 无外观控件 | 标题为标题层级文本；状态同时以文字呈现，不只靠颜色 |
| `Card` / `Section` | 分组容器：标题、说明、动作槽、内容 | `Card` 无外观控件 | 标题可见，内容 Tab 顺序自然 |
| `Button` / `IconButton` / `SplitButton` | 主要/默认/弱化/危险四档 + 图标按钮 | WPF `Button` + 样式 | 全部设 `FocusVisual.Ring`；IconButton **必须**带 `AutomationProperties.Name` |
| `TextField` / `NumberField` | 文本与数值输入，含只读态与禁用态 | WPF `TextBox` + 样式 | 焦点由边框加粗 + 焦点色呈现，而非外框矩形 |
| `EnumSelector` | 受限取值选择 | WPF `ComboBox` + 模板 | 焦点环 + 弹出层键盘可达 |
| `SearchBox` | 带占位符与检索字形的筛选输入 | `SearchBox` 无外观控件（内含 `TextBox`） | 内部编辑器获焦时外框呈现焦点态 |
| `StatusBadge` | 状态标记；`Tone` 取自令牌 | `StatusBadge` 无外观控件 | 文字始终存在，颜色只作冗余通道 |
| `ValidationMessage` / `ErrorBanner` | 呈现一个 `SurfaceStatus`：标题、明细、稳定 code 列表、重试可供性 | `ErrorBanner` 无外观控件 | code 逐条可读；不隐藏、不改写 |
| `EmptyState` | “这里没有内容，且这是合法答案” | `EmptyState` 无外观控件 | 标题 + 说明文本 |
| `LoadingState` | 不确定进度 + **原因**，避免匿名转圈 | `LoadingState` 无外观控件 | 说明文本可读 |
| `ProgressState` | 确定进度条（仅展示） | WPF `ProgressBar` + 样式 | 进度不作为状态判断 |
| `Dialog` / `ConfirmationDialog` | 阻塞式确认 | **本轮未实现**，见 §11 | — |
| `DataGrid` | 大表格；行/列双向虚拟化 | WPF `DataGrid` + 样式 | 单元格焦点环；列标题可读 |
| `TreeView` | 层级结构 | WPF `TreeView` + 样式 | 展开器可键盘操作；行焦点环 |
| `PropertyPanel` / `PropertyRow` | 标签—值对，值可切换等宽 | `PropertyRow` 无外观控件 | 值带 ToolTip，省略号不丢信息 |
| `LogViewer` | 虚拟化等宽日志列表 | `ListBox` + `Log.Virtualized` 样式 | 横向滚动；每行等宽 |
| `Toast` / `NotificationCenter` | 通知队列 | `ShellViewModel.Notifications`（**UI 未实现**，见 §11） | — |

### 4.1 虚拟化

虚拟化在**样式层**统一设置（`Themes/Controls.Data.xaml`），不由各页面各自开启。原因是它的失效是静默的：列表停止虚拟化后依然渲染正确，只是每行分配一个容器，到几千行才卡死。

三项必须同时成立，任一项错误即失效：

- `ScrollViewer.CanContentScroll = True`（把列表放进普通 `ScrollViewer` 会把它改成 `False`，从而静默关闭虚拟化）
- `VirtualizingPanel.IsVirtualizing = True`
- `VirtualizingPanel.VirtualizationMode = Recycling`

`DataGrid` 另需 `EnableRowVirtualization` 与 `EnableColumnVirtualization`。Gallery 的 1000 行样例存在的目的就是让这里的回归可见。

---

## 5. PEP 领域组件

每个组件按统一字段说明。分类取值：**G**=通用组件、**P**=PEP 专属、**F**=未来派生产品组件。

### 5.1 ProductDefinitionHeader / ProductIdentityEditor

| 字段 | 内容 |
|---|---|
| 职责 | 展示与编辑 Definition 身份：`product_id`、`product_version`、`display_name`、`family`、`owner_team`；同时展示 `semantic_digest` 与 `source_revision` |
| 非职责 | 不计算摘要；不判定身份合法性；不执行保存 |
| 输入 ViewModel | `ProductIdentityView`（不可变） |
| 输出 | `SaveCommand`（条件写，携带打开时捕获的 `expected_source_revision`） |
| 状态 | 八类全支持；`Stale` 用于他人已移动源修订；`read-only` 修饰用于无写权限 |
| 错误映射 | `PEP.DEFINITION.REVISION_CONFLICT → Stale`；`PEP.SCHEMA.* → Invalid`；`PEP.DEFINITION.NOT_FOUND → Failed` |
| 虚拟化 | 否 |
| 分类 | **P** |
| 键盘 | 字段 Tab 顺序即视觉顺序；摘要值可选中复制 |
| 最小测试 | `designer_opens_definition_and_marks_selection`、`conditional_save_uses_source_revision_and_conflict_is_stale` |

**必须同时展示两种 Revision**：只展示其一会诱导实现者或用户把语义摘要当作并发控制依据，而契约明确禁止（Application Contract §7，DefinitionRepo 禁止行为）。

### 5.2 PlatformReleaseSelector

| 字段 | 内容 |
|---|---|
| 职责 | 展示/编辑 `platform_release.compat_range`；求解后展示解析到的精确 Release |
| 非职责 | 不解析范围；不选择精确 Release（那是 Resolver 的结果） |
| 输入 | `ProductIdentityView.PlatformReleaseCompatRange` + `ResolvedPlanView.PlatformReleaseId` |
| 输出 | 范围变更 → 触发 `Stale` |
| 状态 | Loading/Ready/Invalid（非法范围）/Stale/read-only/disabled |
| 错误映射 | `PEP.CATALOG.INVALID_VERSION_RANGE → Invalid` |
| 虚拟化 | 否 |
| 分类 | **P** |
| 键盘 | 文本输入 + 焦点态 |
| 最小测试 | 由 `editing_after_resolve_marks_plan_stale_and_blocks_derive` 覆盖 |

### 5.3 CapabilitySelector

| 字段 | 内容 |
|---|---|
| 职责 | 按 ID 勾选能力；区分**显式选择**与 **requires 闭包自动引入**；筛选；显示版本与摘要 |
| 非职责 | 不求解闭包；不判定冲突；不写文件 |
| 输入 | `ObservableCollection<CapabilitySelectionItem>`（包裹不可变 `CapabilityRow`，可变的只有 `IsSelected` 与 `Origin`） |
| 输出 | 勾选变更事件 → ViewModel 重算 `SelectedCapabilityCount` 并把面标记 `Stale` |
| 状态 | 八类全支持；闭包成员的复选框**禁用**（正交修饰用在行级） |
| 错误映射 | `PEP.RESOLVER.INVALID_CONSTRAINT → Invalid`（所选能力不在该精确 Release 目录中） |
| 虚拟化 | **必须**。1000+ 行 |
| 分类 | **P** |
| 键盘 | 列表方向键移动焦点；空格切换；焦点与选中视觉分离 |
| 最小测试 | `requires_closure_member_is_not_reported_as_conflict`、`capability_catalogue_is_large_enough_to_exercise_virtualization` |

闭包成员不可单独取消：取消它的 requires 边会立刻把它加回来，一个可点击的复选框会对用户撒谎。Workbench 设计 §4 明确要求把自动引入呈现为闭包而**不是冲突**。

### 5.4 CapabilityDependencyTree

| 字段 | 内容 |
|---|---|
| 职责 | 可视化 requires 闭包；逐节点说明为何在集合中 |
| 非职责 | 不计算闭包 |
| 输入 | `IReadOnlyList<CapabilityTreeNode>`（含 `Origin` 与 `Explanation`） |
| 输出 | 选中节点 → 跳转到 CapabilitySelector 对应行（本轮未接线） |
| 状态 | Loading/Empty（尚未求解）/Ready/Stale/read-only |
| 错误映射 | 继承自 ResolveAsync |
| 虚拟化 | **建议**。闭包在大型产品线下可达数百节点，样式已启用 |
| 分类 | **P** |
| 键盘 | `TreeView` 原生方向键；展开器可键盘操作 |
| 最小测试 | `requires_closure_member_is_not_reported_as_conflict` 断言 `runtime.core` 的 `Origin=RequiredClosure` |

### 5.5 ConflictViewer

| 字段 | 内容 |
|---|---|
| 职责 | 呈现 subset-minimal 冲突集，**每条给出可执行的解释与定位** |
| 非职责 | 不求解；不判定最小性；不自动修复 |
| 输入 | `IReadOnlyList<ConflictEntry>`（`Subject` / `ConflictKind` / `Explanation` / `Location`） |
| 输出 | 无写命令（第一版只读） |
| 状态 | Loading/Empty（无冲突）/Conflict/Stale/read-only |
| 错误映射 | `PEP.RESOLVER.UNSATISFIABLE → Conflict`（不是 Failed） |
| 虚拟化 | 否（最小冲突集按定义很小） |
| 分类 | **P** |
| 键盘 | 条目可 Tab；`Location` 可复制 |
| 最小测试 | `resolve_conflict_yields_minimal_conflict_set`（含重复求解的稳定性断言） |

本页**渲染 Designer 最近一次求解的结果，不自行再求一次**。同一份定义在两个页面各自求出两套冲突集，正是 Workbench 设计 §7.5 判定为架构违规的“入口私有事实”。

### 5.6 ProductExtensionList

| 字段 | 内容 | |
|---|---|---|
| 职责 | 列出扩展引用：`extension_id`、`version_range`、签名状态 | |
| 非职责 | 不校验封套；不打包；不签名 | |
| 输入 | `IReadOnlyList<ProductExtensionView>` | |
| 输出 | 第一版只读列表 | |
| 状态 | Loading/Empty/Ready/**Warning（Mock 签名）**/Invalid/read-only | |
| 错误映射 | `PEP.SCHEMA.EXTENSION_RANGE → Invalid` | |
| 虚拟化 | 否（第一版规模小） | |
| 分类 | **P** | |
| 键盘 | 列表项可 Tab | |
| 最小测试 | 见 §11 覆盖缺口 | |

**Mock 签名必须以 Warning 呈现，不得呈现为 Ready。** 契约明确禁止 Mock Signer 宣称 trusted/production。

### 5.7 TemplateAndBrandSelector

职责：选择 `template` 与 `brand`（按 ID 引用，内容摘要在 Plan 绑定）。非职责：不解析模板内容、不预览渲染结果。输入 `TemplateBrandView`。状态：Loading/Ready/Invalid/Stale/read-only/disabled。虚拟化：否。分类 **P**。最小测试：见 §11 覆盖缺口。

### 5.8 LicenseFeatureMappingEditor

职责：编辑 `capability_id → feature_id` 映射。非职责：不判定授权有效性、不联网校验。输入 `IReadOnlyList<LicenseFeatureMappingView>`。状态：全八类 + 两修饰；`Invalid` 用于映射引用了未选中的能力。错误映射：`PEP.SCHEMA.CAPABILITIES → Invalid`。虚拟化：否。分类 **P**。最小测试：见 §11 覆盖缺口。

### 5.9 ResolvedPlanSummary

| 字段 | 内容 |
|---|---|
| 职责 | 展示 `variant_id`、`plan_digest`、精确 `platform_release_id`、闭包/扩展/模板计数 |
| 非职责 | 不计算 variant；不校验摘要 |
| 输入 | `ResolvedPlanView` |
| 输出 | “查看 Plan”（本轮未实现） |
| 状态 | Loading/Empty（未求解）/Ready/**Stale（求解后定义被编辑）**/read-only |
| 错误映射 | 继承自 ResolveAsync |
| 虚拟化 | 否 |
| 分类 | **P** |
| 键盘 | 摘要值可选中复制；等宽呈现 |
| 最小测试 | `editing_after_resolve_marks_plan_stale_and_blocks_derive` |

### 5.10 PipelineStageTimeline

| 字段 | 内容 |
|---|---|
| 职责 | 呈现派生阶段进展、逐阶段结果与说明 |
| 非职责 | 不推进阶段；不由进度百分比推断状态 |
| 输入 | `ObservableCollection<PipelineStageItem>`（含 `ContractStages` 溯源） |
| 输出 | 选中阶段 → 过滤日志（本轮未接线） |
| 状态 | Loading/Empty（未发起）/Ready/Warning（已取消）/Failed/read-only |
| 错误映射 | `PEP.OPERATION.PROCESS_LOST → Failed` + `StartNewOperation` |
| 虚拟化 | 否（固定 7 行） |
| 分类 | **P** |
| 键盘 | 行可 Tab；ToolTip 给出该行覆盖的契约 stage |
| 最小测试 | `pipeline_stage_map_is_total_and_non_overlapping`、`accepted_is_not_success_terminal_comes_from_events`、`derivation_failure_surfaces_stable_code_and_new_operation` |

见 **GAP-UI-02**：线框七行 vs 契约九 stage。Spike 保留全部九个 stage，显式分组为七行，并在运行期断言映射是全覆盖且不重叠。

### 5.11 BuildOutputPanel

职责：列出受管 `ArtifactRef`（路径、摘要、来源）。非职责：不打开文件、不返回裸临时路径句柄（契约明确禁止）。输入 `ObservableCollection<BuildOutputRow>`。状态：Loading/Empty/Ready/Failed/read-only。虚拟化：**必须**（组合物 + 产物可达数百项）。分类 **P**。最小测试：由 `accepted_is_not_success_terminal_comes_from_events` 间接覆盖（断言事件携带的 ArtifactRef 进入面板）。

### 5.12 LogViewer（PEP 用法）

职责：按 `after_sequence` 续读、按 `event_id` 去重后的事件行。非职责：不补猜缺号、不把大文本内联（契约要求日志大文本存 Artifact，事件只携带引用）。输入 `ObservableCollection<LogLine>`。状态：Loading/Empty/Ready/read-only。虚拟化：**必须**。分类 **G**（容器通用）+ **P**（事件语义）。最小测试：`event_stream_is_deduplicated_and_cursor_is_monotonic`。

### 5.13 DistributionSummary / ReleaseBindingCard

职责：呈现 `release_key → candidate_id + distribution_id + publication_id + published_utc + binding_version` 的一次可见绑定。非职责：不发布、不重新签名、不改绑。输入 `DistributionView`。状态：Loading/Empty/Ready/Conflict（发布键冲突）/read-only。错误映射：`PEP.PUBLICATION.RELEASE_KEY_CONFLICT → Conflict`。虚拟化：建议（发布库随时间增长）。分类 **P**。最小测试：见 §11 覆盖缺口。

### 5.14 BuildRecordViewer

| 字段 | 内容 |
|---|---|
| 职责 | 呈现 Build Record：身份、阶段、Conformance 分层、输出与哈希、定稿状态 |
| 非职责 | 不计算 `record_hash`；**draft 不得显示最终 record_hash**（契约 §4.3） |
| 输入 | `BuildRecordView`（`IsDraft` 由 `RecordState` 派生，而不是散落在 XAML 里的空值判断） |
| 输出 | 只读 |
| 状态 | Loading/Empty/Ready/**Warning（draft）**/Failed/read-only |
| 错误映射 | `PEP.DEFINITION.NOT_FOUND → Failed` |
| 虚拟化 | 输出列表**必须**虚拟化 |
| 分类 | **P** |
| 键盘 | 全部哈希可选中复制；省略号处 ToolTip 给全值 |
| 最小测试 | 见 §11 覆盖缺口（`IsDraft` 分支目前只有 Mock 成功路径） |

Conformance 分层中 `SKIPPED` 与 `NOT_APPLICABLE` **必须**与 `PASS` 视觉区分——契约把“把 SKIPPED 当 PASS”列为 ConformanceProvider 的禁止行为。`ToneConverter` 把 `Skipped` 映射为 Warning 而非 Success，是该规则在 UI 层的落点。

### 5.15 ProvenanceTracePanel

职责：现场 Manifest 定位符 → Publication → Candidate → Record → Plan → Platform Release → Definition 摘要 → `record_hash` 的完整链条。非职责：不重算任何摘要、不比较语义等价。输入 `IReadOnlyList<ProvenanceStep>`。状态：Loading/Empty（未输入定位符）/Ready/Failed（定位符未命中）/read-only。虚拟化：否。分类 **P**。键盘：每一步的值等宽、可选中、省略处带 ToolTip。最小测试：见 §11 覆盖缺口。见 **GAP-UI-05**：反查查询在已批准投影中不存在。

### 5.16 未来派生产品组件（本轮不实现）

以下组件按当前边界属于**未来子产品界面**，本文只登记分类，不给出设计：2D/3D Viewer、Workflow 节点画布、Recipe 编辑器、设备配置面板、现场运行监控。分类 **F**。

---

## 6. 页面—组件映射表

| 页面 | 通用组件 | PEP 领域组件 | 第一版深度 | Spike 状态 |
|---|---|---|---|---|
| Dashboard | AppShell、Card、StatusBadge、EmptyState、LoadingState、DataGrid | （磁贴聚合，无专属组件） | 最小 | 已实现 |
| Product Catalog | SearchBox、Card、DataGrid/List、EmptyState | ProductCatalogRow | 列表级 | 已实现 |
| Product Designer | CommandBar、Card、TextField、PropertyPanel、SearchBox、Button、ErrorBanner | ProductDefinitionHeader、ProductIdentityEditor、PlatformReleaseSelector、CapabilitySelector、ProductExtensionList、TemplateAndBrandSelector、LicenseFeatureMappingEditor、ResolvedPlanSummary | **核心** | 已实现 |
| Capability Browser | SearchBox、Card、List、PropertyPanel | CapabilityRow（只读） | 只读 | 已实现 |
| Dependency / Conflict Viewer | Card、TreeView、ErrorBanner | CapabilityDependencyTree、ConflictViewer | **核心** | 已实现 |
| Build / Test Pipeline | CommandBar、Card、ProgressState、LogViewer、Button（危险态） | PipelineStageTimeline、BuildOutputPanel | **核心** | 已实现 |
| Packaging / Publishing | Card、PropertyPanel、StatusBadge、Button | DistributionSummary（Manifest 预览 + 签名状态） | 最小 | 已实现（发布动作禁用） |
| Release Center | Card、List | ReleaseBindingCard | 列表级 | 已实现 |
| Build Record 与现场版本反查 | TextField、Card、List | ProvenanceTracePanel、BuildRecordViewer | 查询级 | 已实现 |
| Product Extension 管理 | List、StatusBadge | ProductExtensionList | 第二阶段（一期只读） | **未实现** |
| Settings / Security | PropertyPanel、TextField | — | 占位 | **未实现** |

后两个页面按 Workbench 设计 §8 属于“保留路线图、第一版只提供只读列表或占位”，Spike 未实现属于范围内，不是缺口。

---

## 7. 组件分类

| 分类 | 判定标准 | 成员 |
|---|---|---|
| **G 通用组件** | 不含 PEP 语义，可原样用于任何 QiVision 桌面应用 | AppShell、NavigationRail、CommandBar、PageHeader、Card、Button 系列、TextField、NumberField、EnumSelector、SearchBox、StatusBadge、ValidationMessage、ErrorBanner、EmptyState、LoadingState、ProgressState、Dialog、DataGrid、TreeView、PropertyPanel、LogViewer（容器）、Toast/NotificationCenter、**SurfaceStateHost** |
| **P PEP 专属组件** | 携带 Product Definition / Plan / Operation / Record 语义 | ProductDefinitionHeader、ProductIdentityEditor、PlatformReleaseSelector、CapabilitySelector、CapabilityDependencyTree、ConflictViewer、ProductExtensionList、TemplateAndBrandSelector、LicenseFeatureMappingEditor、ResolvedPlanSummary、PipelineStageTimeline、BuildOutputPanel、DistributionSummary、ReleaseBindingCard、BuildRecordViewer、ProvenanceTracePanel |
| **F 未来派生产品组件** | 属于子产品而非 PEP 母产品 | 2D/3D Viewer、Workflow 节点画布、Recipe 编辑器、设备配置面板、现场运行监控 |

`SurfaceStateHost` 被刻意归入 **G**：八类状态模型不含 PEP 语义，QiVision 其他桌面产品同样需要它。它是本 Spike 中最值得复用的一个自研件。

---

## 8. 现成 / 自研 / 第三方决策表

判定原则：

- Button、TextBox、Tree、Grid 等基础能力**不重复造轮子**；
- QiVision **只自研带产品语义的组件**；
- Docking、主题、图标、复杂 DataGrid 可调研第三方候选，**本轮不引入依赖**。

| 组件类别 | 结论 | 理由 | 第三方候选（仅调研） |
|---|---|---|---|
| Button / TextBox / ComboBox / CheckBox / ProgressBar | **WPF 原生即可** | 原生控件功能完备，只需样式化 | 无必要 |
| ScrollBar / ToolTip | **WPF 原生 + 重样式** | 默认视觉不适配深色面，但行为无需替换 | 无必要 |
| TreeView | **WPF 原生即可** | 层级 + 虚拟化 + 键盘导航齐备 | 无必要 |
| DataGrid（当前规模） | **WPF 原生即可** | 1000 行下行/列虚拟化可用（本 Spike 已渲染验证结构，性能未测，见 §10） | 数据量或列冻结/分组需求上升后再评估商业网格 |
| Docking / 多文档布局 | **本轮不需要** | 第一版是固定页面导航，不是可停靠工作区 | AvalonDock (Dirkster.AvalonDock)、Dragablz |
| 主题 / 控件皮肤 | **QiVision 自研令牌体系** | 令牌必须服从 QiVision 的状态语义（八类状态 + 两修饰），第三方主题包按自己的语义组织颜色，接进来会产生第二套状态词汇 | WPF-UI (lepoco)、MahApps.Metro、MaterialDesignInXamlToolkit |
| 图标 | **本轮用 Unicode 几何符号** | 无资源依赖、无字体缺字风险（见 §2.5 实测结论） | Segoe Fluent Icons（随 OS）、Fluent System Icons |
| 图表 / 可视化 | **本轮不需要** | 第一版无图表需求 | OxyPlot、ScottPlot、LiveCharts2 |
| MVVM 基础设施 | **自研极小实现** | 只需 `ObservableObject` + 两个 Command，引入工具包会带来源生成器与包依赖 | CommunityToolkit.Mvvm、ReactiveUI |
| **八类状态宿主 `SurfaceStateHost`** | **必须 QiVision 自研** | 状态语义直接来自 PEP Application Contract 的 category/retryability，没有任何第三方能提供 | 无 |
| **ErrorBanner（稳定 code 呈现）** | **必须 QiVision 自研** | 必须逐字呈现 Error Registry code 与 retryability | 无 |
| **全部 PEP 领域组件（§5）** | **必须 QiVision 自研** | 携带产品语义 | 无 |

### 8.1 第三方候选评估要求

**本表中的第三方候选是调研记录，不是采用建议，也不构成事实断言。** 依据仓库规则，商业厂商与开源项目的许可证、维护状态与兼容性属于可能变化的事实，**采用前必须逐项核对当前官方来源并记录查证日期**。任何候选进入正式 Workbench 前，必须补齐下表并经批准：

| 必须查证的字段 | 说明 |
|---|---|
| 许可证 | 精确 SPDX 标识与版本；是否要求署名、是否传染 |
| 商业使用 | 是否允许闭源商业分发；是否有营收/规模门槛；是否需要按开发者授权 |
| 维护活跃度 | 最近发布日期、未决 issue 规模、是否有单点维护者风险 |
| WPF/.NET 兼容性 | 是否支持本仓库当前的 .NET 目标框架；是否支持 Windows ARM64（若纳入目标） |
| 替换成本 | 是否侵入 XAML 语法/命名空间；能否被隔离在一层适配之后；移除需要改动多少文件 |
| 供应链 | 传递依赖数量；是否有原生二进制；是否可离线还原 |

本 Spike **未引入任何第三方包**，`dotnet build` 无任何 `PackageReference`，因此上述评估在本轮不阻塞任何结论。

---

## 9. 可运行 Component Gallery Spike

位置：`spikes/pep-workbench-ui/`。独立解决方案 `QiVision.Pep.WorkbenchUi.slnx`，**未接入** `QiVisionPlatform.sln`，未被产品构建图引用。

| 工程 | 目标框架 | 作用 |
|---|---|---|
| `QiVision.Pep.WorkbenchUi.Core` | `net10.0` | 无头呈现核心：UI 只读模型、`IForgeGateway`、Mock 网关、`IUiDispatcher`、异步命令、全部页面 ViewModel |
| `QiVision.Pep.WorkbenchUi.Gallery` | `net10.0-windows` | WPF：令牌、通用组件、PEP 组件模板、11 个页面、离屏渲染自检 |
| `QiVision.Pep.WorkbenchUi.Tests` | `net10.0` | 控制台测试运行器（与 `pep-dotnet/tests/*` 相同约定） |

Core 刻意目标 `net10.0` 而非 `net10.0-windows`：ViewModel 层必须能在没有 WPF、没有桌面会话、没有 Dispatcher 的情况下构造并测试。这条约束正是把业务形态的逻辑挡在 View 之外的机制。

### 9.1 要求项对照

| 要求 | 实现 | 证据 |
|---|---|---|
| 1 左侧导航与页面 Shell | `MainWindow.xaml` NavigationRail + PageHeader + 内容宿主 + 状态条 | 全部 22 张渲染图 |
| 2 Product Designer | 身份、Release 范围、能力选择、扩展/模板/授权、ResolvedPlanSummary | `*-02-ProductDesigner.png` |
| 3 Capability 选择与依赖展示 | CapabilitySelector（1000 行）+ CapabilityDependencyTree | `*-02`、`*-04` |
| 4 冲突状态 | ConflictViewer + `Conflict` 状态 + 逐条解释 | `resolve_conflict_yields_minimal_conflict_set`；状态画廊第 6 卡 |
| 5 Pipeline 七阶段状态 | PipelineStageTimeline（七行覆盖九 stage）+ 事件流日志 | `*-05-Pipeline.png` |
| 6 Build Record 查看 | ProvenanceTracePanel + BuildRecordViewer + Conformance 分层 | `*-08-BuildRecord.png` |
| 7 八类状态 | 状态画廊逐卡演示，样本经真实错误码映射产生 | `*-09-StateGallery.png` |
| 8 1000 项虚拟化 | CapabilitySelector（ListBox）与组件画廊（DataGrid）各一份 | `*-10-ComponentGallery.png`；`capability_catalogue_is_large_enough_to_exercise_virtualization` |
| 9 键盘导航与焦点可见性 | `FocusVisual.Ring`、`IsKeyboardFocused` 触发、`Ctrl+1..9`/`Ctrl+B`/`Ctrl+D`/`F5` | 见 §10 NOT_VERIFIED 说明 |

### 9.2 演示数据

全部来自 `docs/pep/examples`（Mock Camera Viewer），逐字转录到 `MockFixtures`：Definition、Capability Catalog、Resolved Plan、Build Record、Distribution Manifest。

**确定性**由 `demonstration_data_is_reproducible_across_instances` 断言：无 `Random`、无 `DateTime.Now`、无 `Guid.NewGuid`；所有时间戳派生自 `build-record.example.json` 的 `started_utc`；所有生成 ID 是索引的纯函数；集合按 Ordinal 稳定排序。1000 项目录 = 5 项真实目录条目 + 995 条合成条目（含 `requires` / `excludes` 字段，作为目录展示数据）。

**求解输出全部为预计算夹具。** Mock 网关按场景返回固定的 `ResolutionOutcome`（计划、闭包来源、最小冲突集），不做闭包遍历、不评估 `excludes`、不投影 Plan——这些是 F-RESOLVER 的规则，在 UI 之后重新实现它们正是本 Spike 要防止的越界。因此 ViewModel 是针对**不透明的引擎输出**受测的，与生产环境一致。

Gallery **不连接真实 Forge、不读写真实仓库、不实现产品生成业务**，界面底栏常驻声明这一点。

---

## 10. 构建与测试结果

命令：

```bash
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\spikes\pep-workbench-ui\build.ps1 -Configuration Release -RunTests -RunRenderSelfTest
```

| 项目 | 结果 |
|---|---|
| .NET SDK | 10.0.302 |
| 基线 | `main@df30c5c`，分支 `claude/pep-workbench-ui-foundation-001` |
| Release 构建 | **0 警告 0 错误**（`TreatWarningsAsErrors` 由仓库 `Directory.Build.props` 强制） |
| ViewModel / 状态转换测试 | **25 / 25 PASS**，退出码 0 |
| 离屏渲染自检 | **22 / 22 页 PASS**（11 页 × 明暗两套主题），退出码 0 |

原始日志：`out/pep-workbench-ui-spike/evidence.log`；渲染 PNG：`out/pep-workbench-ui-spike/render/`。`out/` 在 `.gitignore` 中，属可重生成产物，用上述命令即可复现。

### 10.1 已验证

- 全部 11 个页面在明暗两套主题下**真实构建视觉树、解析资源、应用模板、完成布局并成功栅格化**为 PNG，且捕获时页面状态与预期一致（Pipeline=Ready/succeeded、ConflictViewer=Ready、Packaging=Warning 等）。
- 八类状态映射与 Error Registry 全量对齐；未知错误码保守降级。
- 求解闭包、冲突集稳定性、条件保存并发冲突、事件去重与游标单调、取消两段语义、幂等启动。
- 全部状态写入经 `IUiDispatcher` 编组；异步命令单飞行、取消不算故障、真实故障不被吞掉。
- 明暗令牌键集合一致；无颜色字面量逃逸出令牌文件。

### 10.2 NOT_VERIFIED

以下项目**未经验证**，不得当作已通过：

| 项目 | 状态 | 原因 |
|---|---|---|
| 真实显示器上的视觉效果 | `NOT_VERIFIED` | 离屏栅格化不覆盖 DPI 缩放、ClearType 次像素渲染、GPU 合成差异 |
| 交互行为（命中测试、悬停、滚动） | `NOT_VERIFIED` | 离屏渲染不产生输入事件 |
| **键盘导航与焦点可见性的实际表现** | `NOT_VERIFIED` | 焦点环样式与 `Ctrl+N` 绑定已实现并随页面渲染，但 Tab 顺序、焦点环实际可见性、快捷键实际触发**必须由人工在真实窗口中确认** |
| **虚拟化实际生效** | `NOT_VERIFIED` | 三项设置已在样式层就位、1000 行数据已就位，但离屏一次性布局realize 的容器数与真实滚动不同，**未测量容器数或帧时间** |
| 大列表性能预算 | `NOT_VERIFIED` | 未设定也未测量任何帧率/内存阈值 |
| 屏幕阅读器可访问性 | `NOT_VERIFIED` | 已设 `AutomationProperties.Name`，但未用任何 AT 工具实测 |
| 高对比度模式 / 色觉障碍 | `NOT_VERIFIED` | 未做对比度测量，未做 WCAG 判定 |

进入正式 Workbench 前，上述每一项都应转为具备明确判定标准的 Work Item，而不是靠“看起来没问题”。

---

## 11. 实际发现的架构缺口

以下缺口在实现 Spike 过程中暴露，**均为真实缺口，需要契约层决定，不能由 UI 自行补齐**。

| ID | 缺口 | 影响的组件/页面 | 当前 Spike 处置 |
|---|---|---|---|
| **GAP-UI-01** | `IForgeApplication.GetBuildRecordAsync` 返回 `ResponseEnvelope<string>`——未类型化的 JSON 字符串。UI 要渲染 BuildRecordViewer / ProvenanceTracePanel 就必须在表现层解析 Record schema，等于把 Record 结构知识放进 UI | BuildRecordViewer、ProvenanceTracePanel、Build Record 页 | 定义了 UI 所需的 `BuildRecordView` 类型化投影；Mock 直接返回该类型 |
| **GAP-UI-02** | 阶段数不一致：Application Contract §5.2 定义**九个** stage；Workbench 设计 §5 线框画**七行**。`initialize` 与 `seal_candidate` 没有自己的行 | PipelineStageTimeline | 保留全部九个 stage，显式分组为七行；`PipelineStageMap.Verify()` 在运行期断言映射全覆盖且不重叠；每行 ToolTip 标注其覆盖的契约 stage。**分组规则本身是 Spike 默认值，不是已批准规则** |
| **GAP-UI-03** | `ResolutionResult.MinimalConflictSet` 是 `IReadOnlyList<string>`，无法承载 Workbench 设计要求的“逐条解释”与定位 | ConflictViewer | 定义了 `ConflictEntry(Subject, ConflictKind, Explanation, Location)` |
| **GAP-UI-04** | `ValidationFinding(RuleId, Location, Message)` **没有 severity 字段**。而 Designer 线框要求显示“0 错误 0 警告”，Build Record 夹具里也确实有 `{errors, warnings}`。UI 无法区分错误与警告 | Product Designer、校验输出 | 全部按 Error 呈现，并在 `UiErrorPresenter.ToValidationStatus` 注释中标注该限制 |
| **GAP-UI-05** | **没有“按现场 Manifest 定位符反查 Build Record”的查询。** 已批准投影只有 `GetBuildRecord(build_record_id)`。而“Build Record 与现场版本反查”是第一版必须的九个页面之一 | Build Record 与现场版本反查（整页） | 在 `IForgeGateway` 声明 `FindBuildRecordByLocatorAsync`，Mock 本地满足；**正式实现前该页无法建立** |
| **GAP-UI-06** | `ValidationResult` / `ResolutionResult` **不携带输入摘要**。而契约 §4.2 要求“保存 Definition 后旧 Analysis 结果不得冒充新 Revision 的结果”。没有输入摘要，UI 无法判定分析结果是否陈旧 | ResolvedPlanSummary、Designer 的 `Stale` 状态 | 在 `ResolutionOutcome` 增加 `InputSemanticDigest`；**这是 UI 增加的字段，不是契约现有字段** |
| **GAP-UI-07** | `DerivationOperationSnapshot` 不含 `Error`。终态 `failed` 时快照给不出结构化错误，UI 必须翻事件流才能拿到 `PepError` | PipelineStageTimeline、BuildOutputPanel | 设计上要求 Pipeline 页始终消费事件流。这是可接受的设计后果，但意味着**任何只读快照的实现都无法单独呈现失败原因**，登记为需确认的设计约束 |
| **GAP-UI-08** | `ListDefinitionsQuery(Filter, Cursor)` 只有一个自由文本 `Filter`，没有结构化筛选/排序契约，而契约又要求“稳定排序” | Product Catalog | Mock 做本地包含匹配；正式实现需要明确筛选与排序契约 |

另有两项**非契约缺口**，属本 Spike 自身的覆盖不足，登记为待办而非阻塞：

- **OD-UI-01 组件测试覆盖不均**：ProductExtensionList、TemplateAndBrandSelector、LicenseFeatureMappingEditor、DistributionSummary、BuildRecordViewer 的 `IsDraft` 分支、ProvenanceTracePanel 目前只有渲染证据，没有 ViewModel 级测试。
- **OD-UI-02 令牌集中化只有一半是自动验证的**：颜色字面量与明暗键集合已由测试守住；间距/圆角/字号的集中化目前只靠评审。若要把 R-TOK-3 变成闸门，需要一条能区分“布局结构数值（Grid 列宽）”与“设计令牌数值（内边距）”的规则。

未实现的组件（本轮范围内、非缺口）：`Dialog` / `ConfirmationDialog`、`Toast` / `NotificationCenter` 的可视层（ViewModel 侧的通知队列已存在）、`SplitButton`、Product Extension 管理页、Settings/Security 页。

---

## 12. 进入正式 Workbench 前必须批准的内容

以下条目**必须经批准后**才能进入正式 Workbench 实现，本文与 Spike 均不构成批准：

1. **OD-PEP-01 Workbench 技术栈与桌面壳形态**。本 Spike 用 .NET/WPF 只是为了回答组件体系问题，不是技术栈决定。
2. **GAP-UI-02 阶段分组规则**：七行显示分组是否成为规范；或 Workbench 线框改为九行；或契约调整 stage 划分。
3. **GAP-UI-01 / 03 / 04 / 05 / 06 的契约修订**：类型化 Build Record 投影、结构化冲突条目、`ValidationFinding` 的 severity、按定位符反查 Record 的查询、Analysis 结果携带输入摘要。这些属于 PEP-0 公共契约写集，只能由指定 Contract Editor 修改，且需要新的 Work Item。
4. **八类状态 + 两个正交修饰的状态模型**本身，作为 Workbench 的规范性 UI 状态词汇。
5. **设计令牌键集合与语义**（§2.3），作为跨页面的规范性词汇。
6. **第三方依赖**：本轮零依赖。任何候选进入前必须补齐 §8.1 表格并单独批准。
7. **可访问性验收标准**：对比度阈值、键盘可达性判定、屏幕阅读器支持范围。当前全部 `NOT_VERIFIED`。
8. **性能预算**：大列表规模上限、可接受帧时间。当前未设定也未测量。

Spike 的隔离性质：它回答了“组件体系应该如何划分、状态模型是否自洽、边界能否守住、原生 WPF 是否够用”这四个问题。它不建立 SDK/Protocol/Plugin/Recording 的长期布局，不修改任何已批准制品，按仓库规则应在回答完这些问题后收口。未解决的生产要求由 §11、§12 进入正式 Work Item。

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 草案 | 首版：设计令牌与集中管理规则；八类状态 + 两正交修饰模型；错误码→呈现映射；通用组件与 16 个 PEP 领域组件规格；页面—组件映射；G/P/F 分类；自研/现成/第三方决策表；可运行 Gallery Spike 与构建/测试/渲染证据；8 项契约缺口与 2 项自身待办；进入正式实现前的批准清单 |
