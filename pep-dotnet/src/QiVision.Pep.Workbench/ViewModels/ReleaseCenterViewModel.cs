using System.Collections.ObjectModel;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>
/// Release Center — the visible release_key → candidate/distribution/publication bindings,
/// straight from ListDistributionsAsync. Read-only in the first phase; publishing happens on the
/// Packaging page, explicitly.
/// </summary>
public sealed class ReleaseCenterViewModel : PageViewModel
{
    private string _filter = string.Empty;
    private string? _nextCursor;
    private PublicationBinding? _selectedBinding;
    private string _exportDestination = string.Empty;
    private DistributionExportResult? _lastExport;

    public ReleaseCenterViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        SearchCommand = new AsyncRelayCommand(dispatcher, _ => LoadAsync());
        LoadMoreCommand = new AsyncRelayCommand(dispatcher, LoadMoreAsync, () => _nextCursor is not null);
        ExportCommand = new AsyncRelayCommand(dispatcher, ExportAsync,
            () => _selectedBinding is not null && !string.IsNullOrWhiteSpace(_exportDestination));
    }

    public override string Title => "Release 中心";

    public override string NavigationGlyph => "⛿";

    public override string Subtitle => "release_key → Candidate + Distribution + Publication 绑定 · 只读";

    public ObservableCollection<PublicationBinding> Bindings { get; } = [];

    public AsyncRelayCommand SearchCommand { get; }

    public AsyncRelayCommand LoadMoreCommand { get; }

    public AsyncRelayCommand ExportCommand { get; }

    public PublicationBinding? SelectedBinding
    {
        get => _selectedBinding;
        set
        {
            if (SetProperty(ref _selectedBinding, value)) ExportCommand.RaiseCanExecuteChanged();
        }
    }

    public string ExportDestination
    {
        get => _exportDestination;
        set
        {
            if (SetProperty(ref _exportDestination, value)) ExportCommand.RaiseCanExecuteChanged();
        }
    }

    public DistributionExportResult? LastExport
    {
        get => _lastExport;
        private set => SetProperty(ref _lastExport, value);
    }

    public string Filter
    {
        get => _filter;
        set => SetProperty(ref _filter, value);
    }

    public bool HasMore => _nextCursor is not null;

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var filter = string.IsNullOrWhiteSpace(Filter) ? null : Filter.Trim();
        var page = await Gateway.ListDistributionsAsync(filter, cursor: null, cancellationToken).ConfigureAwait(false);
        if (!page.IsCompleted || page.Value is null)
        {
            return StatusFor(page);
        }

        Publish(() =>
        {
            Bindings.Clear();
            foreach (var binding in page.Value.Items)
            {
                Bindings.Add(binding);
            }

            _nextCursor = page.Value.NextCursor;
            RaisePropertyChanged(nameof(HasMore));
            LoadMoreCommand.RaiseCanExecuteChanged();
        });

        return page.Value.Items.Count == 0
            ? new SurfaceStatus(
                WorkbenchSurfaceState.Empty,
                headline: "尚无发布绑定",
                detail: "构建成功后在打包/发布页显式发起发布，绑定会出现在这里。")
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
        var page = await Gateway.ListDistributionsAsync(filter, cursor, cancellationToken).ConfigureAwait(false);
        if (!page.IsCompleted || page.Value is null)
        {
            Status = StatusFor(page);
            return;
        }

        Publish(() =>
        {
            foreach (var binding in page.Value.Items)
            {
                Bindings.Add(binding);
            }

            _nextCursor = page.Value.NextCursor;
            RaisePropertyChanged(nameof(HasMore));
            LoadMoreCommand.RaiseCanExecuteChanged();
        });
    }

    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        var binding = SelectedBinding;
        if (binding is null) return;
        var result = await Gateway.ExportDistributionAsync(
            binding.ReleaseKey,
            binding.CandidateId,
            ExportDestination.Trim(),
            "wb-export-" + Guid.NewGuid().ToString("N"),
            cancellationToken).ConfigureAwait(false);
        Publish(() =>
        {
            LastExport = result.Value;
            Status = result.IsCompleted && result.Value is not null
                ? new SurfaceStatus(WorkbenchSurfaceState.Ready, "导出完成", result.Value.DestinationDirectory)
                : StatusFor(result);
        });
    }
}
