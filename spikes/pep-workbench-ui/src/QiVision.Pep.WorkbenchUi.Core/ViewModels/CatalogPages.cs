using System.Collections.ObjectModel;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.Presentation;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.ViewModels;

/// <summary>Home / Dashboard: recent products, running pipelines, failures, asset-library health.</summary>
public sealed class DashboardViewModel : PageViewModel
{
    public DashboardViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
    }

    public override string Title => "Dashboard";

    public override string NavigationGlyph => "◈";

    public override string Subtitle => "最近产品、进行中流水线、失败告警、资产库健康";

    public ObservableCollection<DashboardTile> Tiles { get; } = [];

    public ObservableCollection<ProductCatalogRow> RecentProducts { get; } = [];

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var products = await Gateway.ListProductsAsync(null, null, cancellationToken).ConfigureAwait(false);
        if (products.IsRejected)
        {
            return UiErrorPresenter.ToStatus(products.Error!);
        }

        var distributions = await Gateway.ListDistributionsAsync(null, null, cancellationToken).ConfigureAwait(false);
        if (distributions.IsRejected)
        {
            return UiErrorPresenter.ToStatus(distributions.Error!);
        }

        var rows = products.Value!.Items;
        var published = distributions.Value!.Items;

        Publish(() =>
        {
            RecentProducts.Clear();
            foreach (var row in rows)
            {
                RecentProducts.Add(row);
            }

            Tiles.Clear();
            Tiles.Add(new DashboardTile("产品定义", rows.Count.ToString(), "Product Catalog 中的定义数", DashboardTileTone.Neutral));
            Tiles.Add(new DashboardTile("已发布 Distribution", published.Count.ToString(), "Release Center 可见绑定", DashboardTileTone.Success));
            Tiles.Add(new DashboardTile("进行中派生", "0", "无正在执行的 Operation", DashboardTileTone.Neutral));
            Tiles.Add(new DashboardTile("签名", "Mock", "Mock Signer 不得宣称 trusted/production", DashboardTileTone.Warning));
        });

        return rows.Count == 0
            ? new SurfaceStatus(UiSurfaceState.Empty, headline: "资产库为空")
            : new SurfaceStatus(UiSurfaceState.Warning,
                headline: "第一阶段签名为 Mock",
                detail: "本页数据来自只读夹具；Mock Signer 显式标注为非受信、非生产。",
                errors: [new UiErrorLine("SPIKE.MOCK_SIGNER", UiSeverity.Warning,
                    "Mock Signer 不得宣称 trusted 或 production。", "Packaging", "F-PACKAGE")]);
    }
}

/// <summary>Product Family / Product Catalog list.</summary>
public sealed class ProductCatalogViewModel : PageViewModel
{
    private string _filter = string.Empty;

    public ProductCatalogViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        SearchCommand = new AsyncRelayCommand(dispatcher, token => LoadAsync(token));
    }

    public override string Title => "Product Catalog";

    public override string NavigationGlyph => "▤";

    public override string Subtitle => "产品线与产品定义清单；OEM 派生以“基产品 + 差异”呈现";

    public ObservableCollection<ProductCatalogRow> Products { get; } = [];

    public AsyncRelayCommand SearchCommand { get; }

    public string Filter
    {
        get => _filter;
        set => SetProperty(ref _filter, value);
    }

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var response = await Gateway.ListProductsAsync(Filter, null, cancellationToken).ConfigureAwait(false);
        if (response.IsRejected)
        {
            return UiErrorPresenter.ToStatus(response.Error!);
        }

        var items = response.Value!.Items;
        Publish(() =>
        {
            Products.Clear();
            foreach (var row in items)
            {
                Products.Add(row);
            }
        });

        return items.Count == 0
            ? new SurfaceStatus(
                UiSurfaceState.Empty,
                headline: "没有匹配的产品定义",
                detail: string.IsNullOrWhiteSpace(Filter) ? "资产库中尚无定义。" : $"筛选条件 “{Filter}” 没有命中。")
            : new SurfaceStatus(UiSurfaceState.Ready, headline: $"{items.Count} 个产品定义");
    }
}

/// <summary>Capability Browser: read-only browse of one exact Platform Release's catalogue.</summary>
public sealed class CapabilityBrowserViewModel : PageViewModel
{
    private string _filter = string.Empty;
    private CapabilityRow? _selected;

    public CapabilityBrowserViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
    }

    public override string Title => "Capability Browser";

    public override string NavigationGlyph => "▦";

    public override string Subtitle => "按精确 Release 浏览 Capability Catalog（第一版只读）";

    public ObservableCollection<CapabilityRow> AllCapabilities { get; } = [];

    public string PlatformReleaseId => MockFixtures.PlatformReleaseId;

    public string Filter
    {
        get => _filter;
        set
        {
            if (SetProperty(ref _filter, value))
            {
                RaisePropertyChanged(nameof(FilteredCapabilities));
                RaisePropertyChanged(nameof(FilteredCount));
            }
        }
    }

    public IEnumerable<CapabilityRow> FilteredCapabilities =>
        string.IsNullOrWhiteSpace(Filter)
            ? AllCapabilities
            : AllCapabilities.Where(row =>
                row.CapabilityId.Contains(Filter, StringComparison.OrdinalIgnoreCase) ||
                row.Summary.Contains(Filter, StringComparison.OrdinalIgnoreCase));

    public int FilteredCount => FilteredCapabilities.Count();

    public CapabilityRow? Selected
    {
        get => _selected;
        set => SetProperty(ref _selected, value);
    }

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var response = await Gateway
            .ListCapabilitiesAsync(MockFixtures.PlatformReleaseId, cancellationToken)
            .ConfigureAwait(false);

        if (response.IsRejected)
        {
            return UiErrorPresenter.ToStatus(response.Error!, isReadOnly: true);
        }

        var rows = response.Value!;
        Publish(() =>
        {
            AllCapabilities.Clear();
            foreach (var row in rows)
            {
                AllCapabilities.Add(row);
            }

            Selected = rows.Count > 0 ? rows[0] : null;
            RaisePropertyChanged(nameof(FilteredCapabilities));
            RaisePropertyChanged(nameof(FilteredCount));
        });

        // The whole page is read-only in the first version: the modifier is set here, not baked
        // into a separate "browser state".
        return rows.Count == 0
            ? new SurfaceStatus(UiSurfaceState.Empty, headline: "该 Release 的目录为空", isReadOnly: true)
            : new SurfaceStatus(
                UiSurfaceState.Ready,
                headline: $"{rows.Count} 项能力 @ {MockFixtures.PlatformReleaseId}",
                detail: "能力版本随精确 Release 冻结；范围声明只存在于 Definition。",
                isReadOnly: true);
    }
}
