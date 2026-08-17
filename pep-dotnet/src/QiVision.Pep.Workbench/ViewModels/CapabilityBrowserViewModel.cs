using System.Collections.ObjectModel;
using System.Text;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>
/// Capability Browser — enumerates Catalog assets of one kind through the public asset API and
/// shows the raw immutable asset bytes for a selected identity. The kind strings are the public
/// Catalog vocabulary ("capability", "platform-release", …); the page never touches asset storage.
/// The capability list is fully enumerated (cursor loop) and rendered through a virtualized list —
/// the 1000-item bound is measured by the conformance gates, not assumed.
/// </summary>
public sealed class CapabilityBrowserViewModel : PageViewModel
{
    /// <summary>Public Catalog asset kinds, as carried by ListAssetsQuery.Kind.</summary>
    public static readonly IReadOnlyList<string> AssetKinds =
        ["capability", "platform-release", "extension", "template", "feature"];

    private string _kind = AssetKinds[0];
    private string _filter = string.Empty;
    private AssetIdentity? _selected;
    private string _selectedContent = string.Empty;
    private readonly List<AssetIdentity> _all = [];

    public CapabilityBrowserViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
    }

    public override string Title => "能力目录";

    public override string NavigationGlyph => "❖";

    public override string Subtitle => "Catalog 资产枚举 · 虚拟化列表 · 选中项显示不可变字节与摘要";

    public ObservableCollection<AssetIdentity> Assets { get; } = [];

    public IReadOnlyList<string> Kinds => AssetKinds;

    public string Kind
    {
        get => _kind;
        set
        {
            if (SetProperty(ref _kind, value))
            {
                _ = LoadAsync();
            }
        }
    }

    public string Filter
    {
        get => _filter;
        set
        {
            if (SetProperty(ref _filter, value))
            {
                Publish(ApplyFilter);
            }
        }
    }

    public int MatchCount => Assets.Count;

    public AssetIdentity? Selected
    {
        get => _selected;
        set
        {
            if (SetProperty(ref _selected, value) && value is not null)
            {
                _ = FetchSelectedAsync(value);
            }
        }
    }

    public string SelectedContent
    {
        get => _selectedContent;
        private set => SetProperty(ref _selectedContent, value);
    }

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var collected = new List<AssetIdentity>();
        string? cursor = null;
        var observedCursors = new HashSet<string>(StringComparer.Ordinal);

        do
        {
            var page = await Gateway.ListAssetsAsync(_kind, versionRange: null, cursor, cancellationToken).ConfigureAwait(false);
            if (!page.IsCompleted || page.Value is null)
            {
                return StatusFor(page);
            }

            collected.AddRange(page.Value.Items);
            cursor = page.Value.NextCursor;
            if (cursor is not null && !observedCursors.Add(cursor))
            {
                return new SurfaceStatus(
                    WorkbenchSurfaceState.ExecutionError,
                    headline: "资产枚举游标重复",
                    detail: "Catalog 返回了重复游标；停止枚举以避免死循环。");
            }
        }
        while (cursor is not null);

        Publish(() =>
        {
            _all.Clear();
            _all.AddRange(collected);
            ApplyFilter();
        });

        return collected.Count == 0
            ? new SurfaceStatus(WorkbenchSurfaceState.Empty, headline: $"目录中没有 kind={_kind} 的资产")
            : SurfaceStatus.Ready;
    }

    private void ApplyFilter()
    {
        Assets.Clear();
        var filter = _filter.Trim();
        foreach (var identity in _all)
        {
            if (filter.Length == 0 ||
                identity.Id.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                identity.Version.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                Assets.Add(identity);
            }
        }

        RaisePropertyChanged(nameof(MatchCount));
    }

    private async Task FetchSelectedAsync(AssetIdentity identity)
    {
        var asset = await Gateway.GetAssetAsync(identity, CancellationToken.None).ConfigureAwait(false);
        Publish(() =>
        {
            if (!Equals(_selected, identity))
            {
                return;
            }

            SelectedContent = asset.IsCompleted && asset.Value is not null
                ? Encoding.UTF8.GetString(asset.Value.Bytes.Span)
                : asset.Error is null ? string.Empty : $"{asset.Error.Code}: {asset.Error.Message}";
        });
    }
}
