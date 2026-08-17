using System.Collections.ObjectModel;
using System.Text.Json;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.UiModels;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>One row of the resolved-plan closure listing (a public plan projection field).</summary>
public sealed record PlanCapabilityRow(string CapabilityId, string Version, int ArtifactCount);

/// <summary>
/// Dependency / Conflict Viewer — renders the session's last ResolutionResult.
///
/// The conflict panel shows ONLY the Resolver's MinimalConflictSet, verbatim and in order; the
/// page never recomputes conflicts, invents source locations, or narrows the set. The dependency
/// panel lists the resolved closure by reading fields of the PUBLIC plan projection document
/// (plan-core), which is presentation, not resolving. Staleness is re-derived on every load by
/// comparing the result's input digest with the currently opened definition.
/// </summary>
public sealed class DependencyConflictViewModel : PageViewModel
{
    private readonly WorkbenchSession _session;
    private string _planSummary = string.Empty;

    public DependencyConflictViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher, WorkbenchSession session)
        : base(gateway, dispatcher)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public override string Title => "依赖与冲突";

    public override string NavigationGlyph => "⛓";

    public override string Subtitle => "只显示 Resolver 返回的 Plan 与 MinimalConflictSet · 不重算冲突";

    public ObservableCollection<PlanCapabilityRow> Closure { get; } = [];

    public ObservableCollection<string> Conflicts { get; } = [];

    public string PlanSummary
    {
        get => _planSummary;
        private set => SetProperty(ref _planSummary, value);
    }

    public string ResolutionDigest => _session.LastResolution?.InputSemanticDigest.Tagged ?? string.Empty;

    public string BoundCatalogSnapshotId => _session.LastResolutionCatalogSnapshotId ?? string.Empty;

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var resolution = _session.LastResolution;
        if (resolution is null)
        {
            return Task.FromResult(new SurfaceStatus(
                WorkbenchSurfaceState.Empty,
                headline: "尚未求解",
                detail: "先在 Product Designer 中执行求解；本页只渲染 Resolver 的结果。"));
        }

        var opened = _session.CurrentDefinition;
        var isStale = opened is not null && resolution.InputSemanticDigest != opened.Summary.SemanticDigest;

        Publish(() =>
        {
            Conflicts.Clear();
            foreach (var conflict in resolution.MinimalConflictSet)
            {
                Conflicts.Add(conflict);
            }

            Closure.Clear();
            PlanSummary = string.Empty;
            if (resolution.Plan is { } plan)
            {
                PlanSummary = $"projection={plan.Projection} · digest={plan.Digest.Tagged}";
                foreach (var row in ReadClosure(plan.CanonicalBytes.Span))
                {
                    Closure.Add(row);
                }
            }

            RaisePropertyChanged(nameof(ResolutionDigest));
            RaisePropertyChanged(nameof(BoundCatalogSnapshotId));
        });

        if (isStale)
        {
            return Task.FromResult(new SurfaceStatus(
                WorkbenchSurfaceState.Stale,
                headline: "求解结果已过期",
                detail: "input_semantic_digest 与当前打开的定义不一致；请回到 Designer 重新求解。内容保留展示，不自动重算。",
                retry: WorkbenchRetryAffordance.ReloadThenRetry));
        }

        if (resolution.MinimalConflictSet.Count > 0)
        {
            return Task.FromResult(new SurfaceStatus(
                WorkbenchSurfaceState.Conflict,
                headline: $"MinimalConflictSet：{resolution.MinimalConflictSet.Count} 项",
                detail: "集合为 subset-minimal；逐项为 Resolver 的机器冲突 ID，原样显示。",
                retry: WorkbenchRetryAffordance.ReloadThenRetry));
        }

        return Task.FromResult(SurfaceStatus.Ready);
    }

    /// <summary>
    /// Reads resolved_capabilities from the public plan projection JSON. A document that cannot be
    /// parsed yields an empty listing rather than a crash — the plan digest line stays visible.
    /// </summary>
    private static IEnumerable<PlanCapabilityRow> ReadClosure(ReadOnlySpan<byte> canonicalBytes)
    {
        var rows = new List<PlanCapabilityRow>();
        try
        {
            using var document = JsonDocument.Parse(canonicalBytes.ToArray());
            if (document.RootElement.TryGetProperty("resolved_capabilities", out var capabilities) &&
                capabilities.ValueKind == JsonValueKind.Array)
            {
                foreach (var capability in capabilities.EnumerateArray())
                {
                    rows.Add(new PlanCapabilityRow(
                        capability.TryGetProperty("capability_id", out var id) ? id.GetString() ?? string.Empty : string.Empty,
                        capability.TryGetProperty("version", out var version) ? version.GetString() ?? string.Empty : string.Empty,
                        capability.TryGetProperty("artifacts", out var artifacts) && artifacts.ValueKind == JsonValueKind.Array
                            ? artifacts.GetArrayLength()
                            : 0));
                }
            }
        }
        catch (JsonException)
        {
            // Unparseable plan bytes: show nothing rather than guessing.
        }

        return rows;
    }
}
