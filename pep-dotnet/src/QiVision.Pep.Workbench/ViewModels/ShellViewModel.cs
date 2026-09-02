using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Workbench.Composition;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.ProductComposer;
using QiVision.Pep.Workbench.UiModels;

namespace QiVision.Pep.Workbench.ViewModels;

public enum AppTheme
{
    Light,
    Dark
}

/// <summary>
/// AppShell ViewModel: navigation, theme, host-processor control and the shutdown protocol.
/// It owns no domain state — which page is current and what theme is applied are presentation
/// concerns and are never persisted into a Product Definition.
/// </summary>
public sealed class ShellViewModel : ObservableObject
{
    private const string BundledSampleProductId = "mock.camera-viewer";
    private const string BundledSampleProductVersion = "0.1.0";

    private readonly IWorkbenchGateway _gateway;
    private readonly WorkbenchHostController? _hostController;
    private PageViewModel _currentPage;
    private AppTheme _theme = AppTheme.Dark;
    private bool _isNavigationExpanded = true;
    private string _bundledSampleStatusText = "显式安装 13 项 Mock Catalog / Composer 资产，并创建、校验、求解示例；不会派生或发布。";

    public ShellViewModel(
        IWorkbenchGateway gateway,
        IUiDispatcher dispatcher,
        WorkbenchSession session,
        WorkbenchHostController? hostController = null)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(session);

        Dispatcher = dispatcher;
        Session = session;
        _gateway = gateway;
        _hostController = hostController;

        Designer = new ProductDesignerViewModel(gateway, dispatcher, session);
        Composer = new ProductComposerViewModel(gateway, dispatcher);
        Pipeline = new PipelineViewModel(gateway, dispatcher, session);
        Packaging = new PackagingPublishingViewModel(gateway, dispatcher, session, hostController);

        Pages =
        [
            new HomeDashboardViewModel(gateway, dispatcher, session),
            new ProductCatalogViewModel(gateway, dispatcher, OpenInDesigner, CreateInDesigner),
            Designer,
            Composer,
            new CapabilityBrowserViewModel(gateway, dispatcher),
            new DependencyConflictViewModel(gateway, dispatcher, session),
            Pipeline,
            Packaging,
            new ReleaseCenterViewModel(gateway, dispatcher),
            new ProvenanceViewModel(gateway, dispatcher),
            new DiagnosticsViewModel(gateway, dispatcher)
        ];

        _currentPage = Pages[0];

        NavigateCommand = new RelayCommand(parameter =>
        {
            if (parameter is PageViewModel page)
            {
                CurrentPage = page;
            }
        });

        ToggleThemeCommand = new RelayCommand(_ => Theme = Theme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark);
        ToggleNavigationCommand = new RelayCommand(_ => IsNavigationExpanded = !IsNavigationExpanded);

        StartProcessorCommand = new AsyncRelayCommand(dispatcher, StartProcessorAsync, () => _hostController is { IsProcessorRunning: false, IsAvailable: true });
        StopProcessorCommand = new AsyncRelayCommand(dispatcher, StopProcessorAsync, () => _hostController is { IsProcessorRunning: true });
        InstallBundledSampleCommand = new AsyncRelayCommand(
            dispatcher,
            InstallBundledSampleAsync,
            () => _hostController is { IsAvailable: true });

        if (_hostController is not null)
        {
            _hostController.ProcessorStateChanged += (_, _) => dispatcher.OnUi(() =>
            {
                RaisePropertyChanged(nameof(IsProcessorRunning));
                RaisePropertyChanged(nameof(ProcessorStateText));
                StartProcessorCommand.RaiseCanExecuteChanged();
                StopProcessorCommand.RaiseCanExecuteChanged();
            });
        }
    }

    public IUiDispatcher Dispatcher { get; }

    public WorkbenchSession Session { get; }

    public IReadOnlyList<PageViewModel> Pages { get; }

    public ProductDesignerViewModel Designer { get; }

    public ProductComposerViewModel Composer { get; }

    public PipelineViewModel Pipeline { get; }

    public PackagingPublishingViewModel Packaging { get; }

    public RelayCommand NavigateCommand { get; }

    public RelayCommand ToggleThemeCommand { get; }

    public RelayCommand ToggleNavigationCommand { get; }

    public AsyncRelayCommand StartProcessorCommand { get; }

    public AsyncRelayCommand StopProcessorCommand { get; }

    public AsyncRelayCommand InstallBundledSampleCommand { get; }

    public PageViewModel CurrentPage
    {
        get => _currentPage;
        set
        {
            if (SetProperty(ref _currentPage, value))
            {
                // Navigation triggers the load; the page itself supersedes any in-flight one.
                _ = value.LoadAsync();
            }
        }
    }

    public AppTheme Theme
    {
        get => _theme;
        set => SetProperty(ref _theme, value);
    }

    public bool IsNavigationExpanded
    {
        get => _isNavigationExpanded;
        set => SetProperty(ref _isNavigationExpanded, value);
    }

    public bool IsProcessorRunning => _hostController?.IsProcessorRunning ?? false;

    public string ProcessorStateText => _hostController is null
        ? "外部宿主"
        : _hostController.IsProcessorRunning ? "处理器运行中" : "处理器已停止（提交仍会被接受，下次启动接管）";

    /// <summary>Signing in the first phase is the approved Mock signer; the shell says so.</summary>
    public string TrustBannerText => "Mock 签名 · 非受信 · 非生产";

    public bool HasBundledSampleInstaller => _hostController is not null;

    public string BundledSampleStatusText
    {
        get => _bundledSampleStatusText;
        private set => SetProperty(ref _bundledSampleStatusText, value);
    }

    private void OpenInDesigner(DefinitionSummary summary)
    {
        Designer.SelectDefinition(summary.ProductId, summary.ProductVersion);
        CurrentPage = Designer;
    }

    private void CreateInDesigner()
    {
        Designer.BeginNewFromTemplate();
        CurrentPage = Designer;
    }

    private async Task StartProcessorAsync(CancellationToken cancellationToken)
    {
        if (_hostController is not null)
        {
            await _hostController.StartAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task StopProcessorAsync(CancellationToken cancellationToken)
    {
        if (_hostController is not null)
        {
            await _hostController.StopAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Explicit, idempotent Alpha walkthrough setup. Catalog assets use the Host administration
    /// surface; Definition creation, validation and resolution still use the same public gateway as
    /// every normal Workbench action. Derivation and publication remain explicit user actions.
    /// </summary>
    private async Task InstallBundledSampleAsync(CancellationToken cancellationToken)
    {
        if (_hostController is null)
        {
            return;
        }

        var installed = await _hostController
            .InstallBundledSampleCatalogAsync(cancellationToken)
            .ConfigureAwait(false);

        Dispatcher.OnUi(() =>
        {
            Designer.BeginNewFromTemplate();
            CurrentPage = Designer;
        });

        await Designer.CreateCommand.ExecuteAsync().ConfigureAwait(false);
        if (Designer.IsNewDefinition)
        {
            // The fixed sample identity may already exist. Never overwrite it: reopen it through
            // the public API and leave user-owned bytes untouched.
            Designer.SelectDefinition(BundledSampleProductId, BundledSampleProductVersion);
            await Designer.LoadAsync(cancellationToken).ConfigureAwait(false);
        }

        if (Designer.Status.State == WorkbenchSurfaceState.Ready)
        {
            await Designer.ValidateCommand.ExecuteAsync().ConfigureAwait(false);
            await Designer.ResolveCommand.ExecuteAsync().ConfigureAwait(false);
        }

        Dispatcher.OnUi(() => BundledSampleStatusText =
            $"示例已就绪：新增 {installed.AddedAssets} 项资产，复用 {installed.ExistingAssets} 项；" +
            "Definition 已打开并完成校验/求解。派生与发布仍需显式操作。");
    }

    /// <summary>
    /// Shutdown protocol (PEP4-C brief §6): first PERSIST a cancellation request for the live
    /// derivation this session started (a durable engine-side request, not a UI flag), then stop
    /// the poll loops, then stop and dispose the host with a bounded wait. Closing the window is
    /// never presented as the operation having succeeded or having been canceled — the durable
    /// Operation keeps its own truth and the next start's recovery scan owns it.
    /// </summary>
    public async Task ShutdownAsync(IWorkbenchGateway gateway, TimeSpan boundedWait)
    {
        ArgumentNullException.ThrowIfNull(gateway);

        try
        {
            if (Pipeline is { HasLiveOperation: true, AttachedOperationId: { } operationId })
            {
                using var cts = new CancellationTokenSource(boundedWait);
                try
                {
                    _ = await gateway.CancelDerivationAsync(operationId, cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Bounded wait elapsed; the durable store still owns the operation's truth.
                }
            }
        }
        finally
        {
            Pipeline.DetachForShutdown();
            Packaging.DetachForShutdown();

            if (_hostController is not null)
            {
                using var stopCts = new CancellationTokenSource(boundedWait);
                try
                {
                    await _hostController.StopAsync(stopCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Bounded stop elapsed; disposal below still tears down the executor tree.
                }

                await _hostController.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
