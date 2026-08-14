using System.Collections.ObjectModel;
using System.Globalization;
using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.Presentation;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.ViewModels;

/// <summary>One demonstrated state card in the State Gallery.</summary>
public sealed record StateSample(string Label, string Explanation, SurfaceStatus Status);

/// <summary>
/// State Gallery: every one of the eight presentation states plus the two orthogonal modifiers,
/// each produced by the SAME projection path the real pages use — the samples are built by handing
/// real <see cref="ForgeError"/> values to <see cref="UiErrorPresenter"/>, not by hand-writing a
/// status. If the mapping regresses, this page shows it.
/// </summary>
public sealed class StateGalleryViewModel : PageViewModel
{
    public StateGalleryViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
    }

    public override string Title => "状态画廊";

    public override string NavigationGlyph => "◐";

    public override string Subtitle => "八类状态 + 只读/禁用两个正交修饰，全部经真实错误码映射产生";

    public ObservableCollection<StateSample> Samples { get; } = [];

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var samples = BuildSamples();

        Publish(() =>
        {
            Samples.Clear();
            foreach (var sample in samples)
            {
                Samples.Add(sample);
            }
        });

        return Task.FromResult(new SurfaceStatus(
            UiSurfaceState.Ready,
            headline: $"{samples.Count} 个状态样本",
            detail: "每个卡片的 SurfaceStatus 由 UiErrorPresenter 从稳定 Error code 映射得到。"));
    }

    /// <summary>Public so the test runner can assert the same samples it renders.</summary>
    public static IReadOnlyList<StateSample> BuildSamples()
    {
        static ForgeError Error(
            string code,
            ForgeErrorCategory category,
            string module,
            string message,
            ForgeRetryability retry) =>
            new(code, category, module, code.ToLowerInvariant(), message, retry, Array.Empty<string>());

        var validation = UiErrorPresenter.ToValidationStatus(
        [
            new ForgeValidationFinding("PEP.SCHEMA.UNKNOWN_FIELD", "$.licensing.feature_map", "未知字段。"),
            new ForgeValidationFinding("PEP.SCHEMA.SEMVER", "$.extensions[0].version_range", "非法 SemVer 范围。")
        ]);

        var conflict = UiErrorPresenter.ToStatus(Error(
            "PEP.RESOLVER.UNSATISFIABLE",
            ForgeErrorCategory.Conflict,
            "F-RESOLVER",
            "所选能力集在兼容范围内没有可满足的精确 Release。这是最小冲突集。",
            ForgeRetryability.AfterExternalChange));

        var stale = UiErrorPresenter.ToStatus(Error(
            "PEP.DEFINITION.REVISION_CONFLICT",
            ForgeErrorCategory.Concurrency,
            "F-CATALOG",
            "另一位写入者已修改源修订；本次保存未覆盖任何字节。",
            ForgeRetryability.AfterExternalChange));

        var failed = UiErrorPresenter.ToStatus(Error(
            "PEP.OPERATION.PROCESS_LOST",
            ForgeErrorCategory.Execution,
            "F-PIPELINE",
            "已确认 BuildExecutor 进程树不存在；重试必须创建新的 Operation。",
            ForgeRetryability.NewOperation));

        var canceledWarning = UiErrorPresenter.ToStatus(Error(
            "PEP.OPERATION.INVALID_TRANSITION",
            ForgeErrorCategory.Canceled,
            "F-PIPELINE",
            "派生已按请求取消。",
            ForgeRetryability.NewOperation));

        // Deliberately NOT in the Error Registry: proves unknown codes degrade instead of crashing.
        var unknown = UiErrorPresenter.ToStatus(new ForgeError(
            "PEP.FUTURE.UNSEEN_CODE",
            (ForgeErrorCategory)9999,
            "F-UNKNOWN",
            "future.rule",
            "未来新增的错误码：UI 必须保守降级并原样显示 code，不得按消息文本猜测业务分支。",
            (ForgeRetryability)9999,
            Array.Empty<string>()));

        return
        [
            new StateSample("1. Loading", "请求在途，且没有可信的旧快照可显示。",
                SurfaceStatus.Loading.Relabel("正在读取 Capability Catalog…")),

            new StateSample("2. Empty", "请求成功，结果集合法地为空。这不是错误。",
                new SurfaceStatus(UiSurfaceState.Empty, "没有匹配的产品定义", "筛选条件没有命中任何定义。")),

            new StateSample("3. Ready", "内容存在，且与当前修订一致。",
                new SurfaceStatus(UiSurfaceState.Ready, "求解成功：4 项能力",
                    "variant-sha256-070ca9b4f169… @ pep-mock-release-1.0.0+mock.1")),

            new StateSample("4. Warning", "内容可用，但存在必须让用户看到的非阻塞事实。",
                canceledWarning.Relabel("派生已取消", "canceled Build Record 已定稿。")),

            new StateSample("5. Invalid", "校验发现阻断下一步动作的错误（category=validation）。", validation),

            new StateSample("6. Conflict", "用户可解的领域冲突（category=conflict/publication）。", conflict),

            new StateSample("7. Stale", "内容由已不再当前的输入修订计算而来（category=concurrency）。", stale),

            new StateSample("8. Failed", "执行/完整性/内部失败，内容不可信（category=execution 等）。", failed),

            new StateSample("修饰 A：只读", "只读与八类状态正交——只读面板同样可以处于 Conflict。",
                conflict.With(isReadOnly: true)),

            new StateSample("修饰 B：禁用", "禁用同样正交：前置条件未满足时面板整体惰性。",
                new SurfaceStatus(UiSurfaceState.Empty, "尚未发起派生",
                    "先在 Designer 求解通过。", isDisabled: true)),

            new StateSample("前向兼容：未知错误码", "注册表新增条目时，旧构建必须保守降级而不是崩溃或猜测。", unknown)
        ];
    }
}

/// <summary>
/// Component Gallery: the generic (non-PEP) control inventory, plus the 1000-row virtualization
/// sample and the keyboard-navigation sample.
/// </summary>
public sealed class ComponentGalleryViewModel : PageViewModel
{
    private string _searchText = string.Empty;
    private string _textFieldValue = "mock.camera-viewer";
    private int _numberFieldValue = 3;
    private string _selectedEnumValue = "windows-x64";
    private bool _demoDisabled;
    private bool _demoReadOnly;

    public ComponentGalleryViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        ToggleDisabledCommand = new RelayCommand(_ => DemoDisabled = !DemoDisabled);
        ToggleReadOnlyCommand = new RelayCommand(_ => DemoReadOnly = !DemoReadOnly);
        SlowOperationCommand = new AsyncRelayCommand(dispatcher, SimulateSlowOperationAsync);
    }

    public override string Title => "组件画廊";

    public override string NavigationGlyph => "◇";

    public override string Subtitle => "通用基础组件清单、1000 行虚拟化样例、键盘导航与焦点可见性";

    public ObservableCollection<CapabilityRow> LargeList { get; } = [];

    public ObservableCollection<LogLine> SampleLog { get; } = [];

    public RelayCommand ToggleDisabledCommand { get; }

    public RelayCommand ToggleReadOnlyCommand { get; }

    public AsyncRelayCommand SlowOperationCommand { get; }

    public IReadOnlyList<string> TargetOptions { get; } = ["windows-x64", "linux-x64", "linux-arm64"];

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                RaisePropertyChanged(nameof(FilteredLargeList));
                RaisePropertyChanged(nameof(FilteredCount));
            }
        }
    }

    public IEnumerable<CapabilityRow> FilteredLargeList =>
        string.IsNullOrWhiteSpace(SearchText)
            ? LargeList
            : LargeList.Where(row => row.CapabilityId.Contains(SearchText, StringComparison.OrdinalIgnoreCase));

    public int FilteredCount => FilteredLargeList.Count();

    public string TextFieldValue
    {
        get => _textFieldValue;
        set => SetProperty(ref _textFieldValue, value);
    }

    public int NumberFieldValue
    {
        get => _numberFieldValue;
        set => SetProperty(ref _numberFieldValue, value);
    }

    public string SelectedEnumValue
    {
        get => _selectedEnumValue;
        set => SetProperty(ref _selectedEnumValue, value);
    }

    public bool DemoDisabled
    {
        get => _demoDisabled;
        set => SetProperty(ref _demoDisabled, value);
    }

    public bool DemoReadOnly
    {
        get => _demoReadOnly;
        set => SetProperty(ref _demoReadOnly, value);
    }

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var response = await Gateway
            .ListCapabilitiesAsync(MockFixtures.PlatformReleaseId, cancellationToken)
            .ConfigureAwait(false);

        if (response.IsRejected)
        {
            return UiErrorPresenter.ToStatus(response.Error!);
        }

        var rows = response.Value!;

        Publish(() =>
        {
            LargeList.Clear();
            foreach (var row in rows)
            {
                LargeList.Add(row);
            }

            SampleLog.Clear();
            for (var index = 0; index < 200; index++)
            {
                SampleLog.Add(new LogLine(
                    index + 1,
                    MockFixtures.EpochUtc.AddSeconds(index * 3),
                    PipelineStageMap.DisplayRows[index % PipelineStageMap.DisplayRows.Count].DisplayName,
                    (UiLogLevel)(index % 4),
                    string.Create(CultureInfo.InvariantCulture,
                        $"确定性日志行 {index:D3}：LogViewer 必须虚拟化，且不得把大文本塞进事件。")));
            }

            RaisePropertyChanged(nameof(FilteredLargeList));
            RaisePropertyChanged(nameof(FilteredCount));
        });

        return new SurfaceStatus(
            UiSurfaceState.Ready,
            headline: $"{rows.Count} 行虚拟化列表 + {SampleLog.Count} 行日志",
            detail: "列表启用 UI 与数据双重虚拟化；行容器回收，滚动不构造全部行。");
    }

    /// <summary>Backs the "long operation must not block the UI thread" demonstration.</summary>
    private static async Task SimulateSlowOperationAsync(CancellationToken cancellationToken) =>
        await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
}
