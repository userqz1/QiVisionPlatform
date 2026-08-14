using System.Collections.ObjectModel;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.Presentation;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.ViewModels;

/// <summary>
/// Dependency / Conflict Viewer.
///
/// It renders the Designer's last resolution rather than resolving again: two pages showing two
/// independently computed conflict sets for the same definition would be exactly the "入口私有事实"
/// the Workbench design forbids.
/// </summary>
public sealed class ConflictViewerViewModel : PageViewModel
{
    private readonly ProductDesignerViewModel _designer;

    public ConflictViewerViewModel(
        IForgeGateway gateway,
        IUiDispatcher dispatcher,
        ProductDesignerViewModel designer)
        : base(gateway, dispatcher)
    {
        _designer = designer ?? throw new ArgumentNullException(nameof(designer));
    }

    public override string Title => "Dependency / Conflict Viewer";

    public override string NavigationGlyph => "⚠";

    public override string Subtitle => "求解结果可视化；无解时呈现最小冲突集与逐条解释";

    public ObservableCollection<CapabilityTreeNode> Closure { get; } = [];

    public ObservableCollection<ConflictEntry> Conflicts { get; } = [];

    public ResolvedPlanView? Plan => _designer.Plan;

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var plan = _designer.Plan;
        var conflicts = _designer.Conflicts.ToArray();

        Publish(() =>
        {
            Closure.Clear();
            if (plan is not null)
            {
                foreach (var node in plan.Closure)
                {
                    Closure.Add(node);
                }
            }

            Conflicts.Clear();
            foreach (var entry in conflicts)
            {
                Conflicts.Add(entry);
            }

            RaisePropertyChanged(nameof(Plan));
        });

        if (conflicts.Length > 0)
        {
            return Task.FromResult(new SurfaceStatus(
                UiSurfaceState.Conflict,
                headline: $"最小冲突集：{conflicts.Length} 项",
                detail: "subset-minimal：移除集合中任一项即可求解。",
                retry: UiRetryAffordance.ReloadThenRetry,
                isReadOnly: true,
                errors: conflicts
                    .Select(entry => new UiErrorLine(entry.ConflictKind, UiSeverity.Error, entry.Explanation, entry.Location, "F-RESOLVER"))
                    .ToArray()));
        }

        if (plan is null)
        {
            return Task.FromResult(new SurfaceStatus(
                UiSurfaceState.Empty,
                headline: "尚无求解结果",
                detail: "先在 Product Designer 中执行求解。",
                isReadOnly: true));
        }

        return Task.FromResult(new SurfaceStatus(
            UiSurfaceState.Ready,
            headline: $"闭包 {plan.ResolvedCapabilityCount} 项，无冲突",
            detail: "requires 闭包自动引入的能力不是冲突。",
            isReadOnly: true));
    }
}

/// <summary>Packaging / Signing / Publishing: manifest preview, signature status, explicit publish.</summary>
public sealed class PackagingViewModel : PageViewModel
{
    public PackagingViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
    }

    public override string Title => "Packaging / Publishing";

    public override string NavigationGlyph => "▣";

    public override string Subtitle => "Manifest 预览、签名状态、显式发布动作";

    public ObservableCollection<ProvenanceStep> ManifestFields { get; } = [];

    public string CandidateId => MockFixtures.CandidateId;

    public string DistributionId => MockFixtures.DistributionId;

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        Publish(() =>
        {
            ManifestFields.Clear();
            ManifestFields.Add(new ProvenanceStep("candidate_id", MockFixtures.CandidateId, "candidate"));
            ManifestFields.Add(new ProvenanceStep("distribution_id", MockFixtures.DistributionId, "distribution"));
            ManifestFields.Add(new ProvenanceStep("variant_id", MockFixtures.VariantId, "plan"));
            ManifestFields.Add(new ProvenanceStep("payload_manifest_digest",
                "sha256:beeae586aff669f8aaa364adde3b2f3da7832414b1fcd6fbbdf26363f3889959", "digest"));
            ManifestFields.Add(new ProvenanceStep("packaging_profile", "mock-directory@1", "profile"));
            ManifestFields.Add(new ProvenanceStep("signature", "mock-sha256-f21c6d…（Mock，非受信、非生产）", "signature"));
        });

        // Warning rather than Ready: a Mock signature must never present as a trusted one.
        return Task.FromResult(new SurfaceStatus(
            UiSurfaceState.Warning,
            headline: "候选可发布，但签名为 Mock",
            detail: "Mock Signer 不得宣称 trusted 或 production。发布是与派生分离的显式动作。",
            errors: [new UiErrorLine("SPIKE.MOCK_SIGNER", UiSeverity.Warning,
                "第一阶段签名是 Mock 签名；真实签名体系属 OD-PEP-03。", "signature", "F-PACKAGE")]));
    }
}

/// <summary>Release Center: published Distribution bindings.</summary>
public sealed class ReleaseCenterViewModel : PageViewModel
{
    public ReleaseCenterViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
    }

    public override string Title => "Release Center";

    public override string NavigationGlyph => "◆";

    public override string Subtitle => "已发布 Distribution、版本、目标平台与支持状态";

    public ObservableCollection<DistributionView> Distributions { get; } = [];

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var response = await Gateway.ListDistributionsAsync(null, null, cancellationToken).ConfigureAwait(false);
        if (response.IsRejected)
        {
            return UiErrorPresenter.ToStatus(response.Error!, isReadOnly: true);
        }

        var items = response.Value!.Items;
        Publish(() =>
        {
            Distributions.Clear();
            foreach (var row in items)
            {
                Distributions.Add(row);
            }
        });

        return items.Count == 0
            ? new SurfaceStatus(UiSurfaceState.Empty, headline: "发布库中没有已发布绑定", isReadOnly: true)
            : new SurfaceStatus(UiSurfaceState.Ready, headline: $"{items.Count} 条发布绑定", isReadOnly: true);
    }
}

/// <summary>
/// Build Record 与现场版本反查.
///
/// The reverse lookup this page performs has no counterpart in the approved Application projection
/// (GAP-UI-05). The page is built against the shape the UI needs so the gap is concrete rather
/// than theoretical.
/// </summary>
public sealed class BuildRecordViewModel : PageViewModel
{
    private string _locator = MockFixtures.DistributionId;
    private BuildRecordView? _record;

    public BuildRecordViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        LookupCommand = new AsyncRelayCommand(dispatcher, LookupAsync);
    }

    public override string Title => "Build Record 反查";

    public override string NavigationGlyph => "⌕";

    public override string Subtitle => "输入现场 Manifest 定位符 → Record → Plan → 全部输入哈希";

    public AsyncRelayCommand LookupCommand { get; }

    public ObservableCollection<ProvenanceStep> Provenance { get; } = [];

    public ObservableCollection<BuildOutputRow> Outputs { get; } = [];

    public ObservableCollection<ConformanceLayerView> ConformanceLayers { get; } = [];

    public ObservableCollection<PipelineStageView> Stages { get; } = [];

    public string Locator
    {
        get => _locator;
        set => SetProperty(ref _locator, value);
    }

    public BuildRecordView? Record
    {
        get => _record;
        private set
        {
            if (SetProperty(ref _record, value))
            {
                RaisePropertyChanged(nameof(IsDraft));
            }
        }
    }

    public bool IsDraft => Record?.IsDraft ?? false;

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken) =>
        LookupCoreAsync(cancellationToken);

    private async Task LookupAsync(CancellationToken cancellationToken)
    {
        Status = SurfaceStatus.Loading;
        Status = await LookupCoreAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<SurfaceStatus> LookupCoreAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Locator))
        {
            return new SurfaceStatus(
                UiSurfaceState.Empty,
                headline: "请输入定位符",
                detail: "现场 Manifest 中的 distribution_id、publication_id、candidate_id 或 build_record_id。",
                isReadOnly: true);
        }

        var response = await Gateway
            .FindBuildRecordByLocatorAsync(Locator.Trim(), cancellationToken)
            .ConfigureAwait(false);

        if (response.IsRejected)
        {
            return UiErrorPresenter.ToStatus(response.Error!, isReadOnly: true);
        }

        var record = response.Value!;
        Publish(() =>
        {
            Record = record;

            Provenance.Clear();
            foreach (var step in MockFixtures.ProvenanceChain)
            {
                Provenance.Add(step);
            }

            Outputs.Clear();
            foreach (var output in record.Outputs)
            {
                Outputs.Add(output);
            }

            ConformanceLayers.Clear();
            foreach (var layer in record.ConformanceLayers)
            {
                ConformanceLayers.Add(layer);
            }

            Stages.Clear();
            foreach (var stage in record.Stages)
            {
                Stages.Add(stage);
            }
        });

        // A draft record must never present a final record_hash.
        return record.IsDraft
            ? new SurfaceStatus(
                UiSurfaceState.Warning,
                headline: "这是 draft Build Record",
                detail: "draft 不得计算或显示最终 record_hash。",
                isReadOnly: true)
            : new SurfaceStatus(
                UiSurfaceState.Ready,
                headline: $"已定稿：{record.BuildRecordId}",
                detail: $"record_hash {record.RecordHash}",
                isReadOnly: true);
    }
}
