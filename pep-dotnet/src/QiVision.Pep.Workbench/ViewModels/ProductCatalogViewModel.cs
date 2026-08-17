using System.Collections.ObjectModel;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>
/// Product Catalog / Definition list. Real operation: ListDefinitionsAsync with the public
/// filter/cursor contract. Selecting a row and invoking 打开 hands the identity to the Designer.
/// </summary>
public sealed class ProductCatalogViewModel : PageViewModel
{
    private readonly Action<DefinitionSummary> _openInDesigner;
    private string _filter = string.Empty;
    private string? _nextCursor;
    private DefinitionSummary? _selected;

    public ProductCatalogViewModel(
        IWorkbenchGateway gateway,
        IUiDispatcher dispatcher,
        Action<DefinitionSummary> openInDesigner)
        : base(gateway, dispatcher)
    {
        _openInDesigner = openInDesigner ?? throw new ArgumentNullException(nameof(openInDesigner));

        SearchCommand = new AsyncRelayCommand(dispatcher, _ => LoadAsync());
        LoadMoreCommand = new AsyncRelayCommand(dispatcher, LoadMoreAsync, () => _nextCursor is not null);
        OpenCommand = new RelayCommand(
            parameter =>
            {
                var summary = parameter as DefinitionSummary ?? Selected;
                if (summary is not null)
                {
                    _openInDesigner(summary);
                }
            },
            parameter => parameter is DefinitionSummary || Selected is not null);
    }

    public override string Title => "产品目录";

    public override string NavigationGlyph => "▤";

    public override string Subtitle => "Product Definition 清单 · 唯一数据源是 IForgeApplication.ListDefinitions";

    public ObservableCollection<DefinitionSummary> Definitions { get; } = [];

    public AsyncRelayCommand SearchCommand { get; }

    public AsyncRelayCommand LoadMoreCommand { get; }

    public RelayCommand OpenCommand { get; }

    public string Filter
    {
        get => _filter;
        set => SetProperty(ref _filter, value);
    }

    public DefinitionSummary? Selected
    {
        get => _selected;
        set
        {
            if (SetProperty(ref _selected, value))
            {
                OpenCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasMore => _nextCursor is not null;

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var filter = string.IsNullOrWhiteSpace(Filter) ? null : Filter.Trim();
        var page = await Gateway.ListDefinitionsAsync(filter, cursor: null, cancellationToken).ConfigureAwait(false);
        if (!page.IsCompleted || page.Value is null)
        {
            return StatusFor(page);
        }

        Publish(() =>
        {
            Definitions.Clear();
            foreach (var summary in page.Value.Items)
            {
                Definitions.Add(summary);
            }

            _nextCursor = page.Value.NextCursor;
            RaisePropertyChanged(nameof(HasMore));
            LoadMoreCommand.RaiseCanExecuteChanged();
        });

        return page.Value.Items.Count == 0
            ? new SurfaceStatus(WorkbenchSurfaceState.Empty, headline: "没有 Product Definition", detail: "在 Product Designer 中新建一个定义。")
            : SurfaceStatus.Ready;
    }

    private async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        var cursor = _nextCursor;
        if (cursor is null)
        {
            return;
        }

        var filter = string.IsNullOrWhiteSpace(Filter) ? null : Filter.Trim();
        var page = await Gateway.ListDefinitionsAsync(filter, cursor, cancellationToken).ConfigureAwait(false);
        if (!page.IsCompleted || page.Value is null)
        {
            Status = StatusFor(page);
            return;
        }

        Publish(() =>
        {
            foreach (var summary in page.Value.Items)
            {
                Definitions.Add(summary);
            }

            _nextCursor = page.Value.NextCursor;
            RaisePropertyChanged(nameof(HasMore));
            LoadMoreCommand.RaiseCanExecuteChanged();
        });
    }
}
