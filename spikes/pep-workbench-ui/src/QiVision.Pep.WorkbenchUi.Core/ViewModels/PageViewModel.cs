using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.Presentation;

namespace QiVision.Pep.WorkbenchUi.Core.ViewModels;

/// <summary>
/// Base for every navigable page.
///
/// It owns the one thing every page shares: a <see cref="Status"/> that is always exactly one of the
/// eight presentation states, driven through a load that is cancellable and never touches UI state
/// off the dispatcher. Pages override <see cref="LoadCoreAsync"/> and are forbidden from setting
/// <see cref="Status"/> to Loading themselves — that is this class's job, so no page can forget it.
/// </summary>
public abstract class PageViewModel : ObservableObject
{
    private SurfaceStatus _status = SurfaceStatus.Loading;
    private CancellationTokenSource? _loadCts;

    protected PageViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
    {
        Gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        Dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        ReloadCommand = new AsyncRelayCommand(dispatcher, _ => LoadAsync());
    }

    protected IForgeGateway Gateway { get; }

    protected IUiDispatcher Dispatcher { get; }

    public abstract string Title { get; }

    public abstract string NavigationGlyph { get; }

    /// <summary>Short line under the title in PageHeader. Static per page.</summary>
    public virtual string Subtitle => string.Empty;

    public AsyncRelayCommand ReloadCommand { get; }

    public SurfaceStatus Status
    {
        get => _status;
        protected set
        {
            // Every write to Status is marshalled. This is the single choke point that makes the
            // "background callbacks must return to the dispatcher" rule structurally true instead
            // of a convention each page has to remember.
            Dispatcher.OnUi(() =>
            {
                if (SetProperty(ref _status, value, nameof(Status)))
                {
                    RaisePropertyChanged(nameof(IsLoading));
                    RaisePropertyChanged(nameof(HasContent));
                }
            });
        }
    }

    public bool IsLoading => Status.State == UiSurfaceState.Loading;

    public bool HasContent => Status.HasUsableContent;

    /// <summary>
    /// Loads or reloads the page. A second call cancels the first: navigating away and back must not
    /// leave two loads racing to write the same Status.
    /// </summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var previous = Interlocked.Exchange(ref _loadCts, null);
        if (previous is not null)
        {
            await previous.CancelAsync().ConfigureAwait(false);
            previous.Dispose();
        }

        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _loadCts = cts;

        Status = SurfaceStatus.Loading;

        try
        {
            var status = await LoadCoreAsync(cts.Token).ConfigureAwait(false);
            if (!cts.Token.IsCancellationRequested)
            {
                Status = status;
            }
        }
        catch (OperationCanceledException) when (cts.Token.IsCancellationRequested)
        {
            // Superseded by a newer load. Leave Status to the winner.
        }
        catch (Exception exception)
        {
            // An unexpected exception is a spike-level defect, not a domain outcome. It is reported
            // as Failed with the type name, never as a fabricated business error.
            Status = new SurfaceStatus(
                UiSurfaceState.Failed,
                headline: "页面加载出现未预期异常",
                detail: $"{exception.GetType().Name}: {exception.Message}",
                retry: UiRetryAffordance.RetrySameRequest);
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts))
            {
                _loadCts = null;
            }

            cts.Dispose();
        }
    }

    /// <summary>
    /// Fetches the page's data and returns the resulting status. Implementations run off the UI
    /// thread and must not touch observable state directly — they publish through the returned
    /// status and through <see cref="Publish"/>.
    /// </summary>
    protected abstract Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken);

    /// <summary>Marshals a content mutation onto the UI thread.</summary>
    protected void Publish(Action action) => Dispatcher.OnUi(action);
}
