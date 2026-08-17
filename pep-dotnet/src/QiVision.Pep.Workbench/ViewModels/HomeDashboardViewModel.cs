using System.Collections.ObjectModel;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.UiModels;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>One dashboard tile: a label and a value that came from a real query.</summary>
public sealed record DashboardTile(string Title, string Value, string Caption);

/// <summary>
/// Home / Dashboard — a session overview assembled ONLY from public queries: definition listing,
/// the current Catalog Snapshot identity, the visible release bindings, and this session's known
/// operations (never a store scan).
/// </summary>
public sealed class HomeDashboardViewModel : PageViewModel
{
    private readonly WorkbenchSession _session;

    public HomeDashboardViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher, WorkbenchSession session)
        : base(gateway, dispatcher)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public override string Title => "工作台";

    public override string NavigationGlyph => "⌂";

    public override string Subtitle => "会话总览 · 全部数字来自公共查询与本会话台账";

    public ObservableCollection<DashboardTile> Tiles { get; } = [];

    public ObservableCollection<DefinitionSummary> RecentDefinitions { get; } = [];

    public ObservableCollection<KnownOperation> SessionOperations => _session.KnownOperations;

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var definitions = await Gateway.ListDefinitionsAsync(filter: null, cursor: null, cancellationToken).ConfigureAwait(false);
        if (!definitions.IsCompleted || definitions.Value is null)
        {
            return StatusFor(definitions);
        }

        var snapshot = await Gateway.GetCatalogSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (!snapshot.IsCompleted || snapshot.Value is null)
        {
            return StatusFor(snapshot);
        }

        var distributions = await Gateway.ListDistributionsAsync(filter: null, cursor: null, cancellationToken).ConfigureAwait(false);
        if (!distributions.IsCompleted || distributions.Value is null)
        {
            return StatusFor(distributions);
        }

        Publish(() =>
        {
            Tiles.Clear();
            Tiles.Add(new DashboardTile(
                "Product Definition",
                definitions.Value.Items.Count + (definitions.Value.NextCursor is null ? string.Empty : "+"),
                "首页条目数；分页续读见产品目录"));
            Tiles.Add(new DashboardTile(
                "Catalog Snapshot",
                Shorten(snapshot.Value.SnapshotId),
                "当前目录快照身份（求解绑定它）"));
            Tiles.Add(new DashboardTile(
                "发布绑定",
                distributions.Value.Items.Count + (distributions.Value.NextCursor is null ? string.Empty : "+"),
                "可见 release_key 绑定数"));
            Tiles.Add(new DashboardTile(
                "本会话 Operation",
                _session.KnownOperations.Count.ToString(),
                "只含会话发起或用户显式提供的 Operation"));

            RecentDefinitions.Clear();
            foreach (var summary in definitions.Value.Items.Take(8))
            {
                RecentDefinitions.Add(summary);
            }
        });

        return SurfaceStatus.Ready;
    }

    private static string Shorten(string identity) =>
        identity.Length <= 28 ? identity : identity[..28] + "…";
}
