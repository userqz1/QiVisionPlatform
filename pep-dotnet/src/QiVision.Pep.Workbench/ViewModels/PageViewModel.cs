using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>
/// Base for every navigable page.
///
/// It owns the one thing every page shares: a <see cref="Status"/> that is always exactly one of
/// the eight presentation states, driven through a load that is cancellable and never touches UI
/// state off the dispatcher. Pages override <see cref="LoadCoreAsync"/> and are forbidden from
/// setting <see cref="Status"/> to Loading themselves — that is this class's job.
///
/// The load-ownership rules below are re-implemented from the reviewed Spike outcome
/// (fc0d837 / d0646a7): the generation claim and source install are one critical section, and the
/// marshalling, ownership check AND status write are one UI callback.
/// </summary>
public abstract class PageViewModel : ObservableObject
{
    private SurfaceStatus _status = SurfaceStatus.Loading;

    /// <summary>Guards <see cref="_loadGeneration"/> and <see cref="_loadCts"/> as one unit.</summary>
    private readonly object _loadGate = new();

    /// <summary>Monotonic load ticket. Only the newest generation may publish a status.</summary>
    private long _loadGeneration;

    private CancellationTokenSource? _loadCts;

    protected PageViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher)
    {
        Gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        Dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        ReloadCommand = new AsyncRelayCommand(dispatcher, _ => LoadAsync());
    }

    protected IWorkbenchGateway Gateway { get; }

    protected IUiDispatcher Dispatcher { get; }

    public abstract string Title { get; }

    public abstract string NavigationGlyph { get; }

    /// <summary>Short line under the title in the page header. Static per page.</summary>
    public virtual string Subtitle => string.Empty;

    /// <summary>
    /// True for pages that exist as development aids (component diagnostics), so the shell can
    /// label them and they can never masquerade as business pages.
    /// </summary>
    public virtual bool IsDevelopmentPage => false;

    public AsyncRelayCommand ReloadCommand { get; }

    public SurfaceStatus Status
    {
        get => _status;
        protected set
        {
            // Every write to Status is marshalled. This single choke point makes the rule
            // "background callbacks must return to the dispatcher" structurally true instead of a
            // convention each page has to remember.
            Dispatcher.OnUi(() => ApplyStatus(value));
        }
    }

    /// <summary>
    /// Writes the field and raises the notifications. Must already be on the UI thread — callers
    /// are responsible for marshalling, which lets an ownership check share one UI callback with
    /// the write it guards.
    /// </summary>
    private void ApplyStatus(SurfaceStatus status)
    {
        if (SetProperty(ref _status, status, nameof(Status)))
        {
            RaisePropertyChanged(nameof(IsLoading));
            RaisePropertyChanged(nameof(HasContent));
        }
    }

    public bool IsLoading => Status.State == WorkbenchSurfaceState.Loading;

    public bool HasContent => Status.HasUsableContent;

    /// <summary>
    /// Loads or reloads the page.
    ///
    /// OWNERSHIP RULE: each call takes a monotonically increasing generation under
    /// <see cref="_loadGate"/>, and only the call whose generation is still the newest may write
    /// <see cref="Status"/> — for the Loading write, the success write AND the exception write.
    /// A superseded load must not repaint the page for any reason.
    ///
    /// The generation is claimed and the new cancellation source installed in ONE critical
    /// section: doing it in two steps opens a window in which a third overlapping call installs
    /// its source first and is then overwritten by an older one, letting a stale result win under
    /// out-of-order completion.
    ///
    /// Cancellation of the superseded source is requested outside the lock (Cancel runs callbacks
    /// synchronously), and its disposal is left to the call that created it — disposing another
    /// call's source makes its Token throw mid-flight.
    /// </summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        CancellationTokenSource cts;
        CancellationTokenSource? previous;
        long generation;

        lock (_loadGate)
        {
            generation = ++_loadGeneration;

            previous = _loadCts;
            cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _loadCts = cts;
        }

        previous?.Cancel();

        PublishIfCurrent(generation, SurfaceStatus.Loading);

        try
        {
            var status = await LoadCoreAsync(cts.Token).ConfigureAwait(false);
            PublishIfCurrent(generation, status);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Superseded by a newer load. Leave Status to the winner.
        }
        catch (Exception exception)
        {
            // An unexpected exception is a Workbench defect, not a domain outcome. It is reported
            // as ExecutionError with the exception type name, never as a fabricated business
            // error — and only if this request still owns the page. A background failure must
            // never kill the UI update loop.
            PublishIfCurrent(generation, new SurfaceStatus(
                WorkbenchSurfaceState.ExecutionError,
                headline: "页面加载出现未预期异常",
                detail: $"{exception.GetType().Name}: {exception.Message}",
                retry: WorkbenchRetryAffordance.RetrySameRequest));
        }
        finally
        {
            lock (_loadGate)
            {
                if (ReferenceEquals(_loadCts, cts))
                {
                    _loadCts = null;
                }
            }

            cts.Dispose();
        }
    }

    /// <summary>
    /// Writes <paramref name="status"/> only while <paramref name="generation"/> is still the
    /// newest load. The marshalling, the ownership check AND the write are ONE UI callback:
    /// checking on the calling thread and then posting an unconditional write would let an older,
    /// already-queued callback repaint a page a newer generation owns.
    /// </summary>
    private void PublishIfCurrent(long generation, SurfaceStatus status) =>
        Dispatcher.OnUi(() =>
        {
            lock (_loadGate)
            {
                if (generation != _loadGeneration)
                {
                    return;
                }
            }

            ApplyStatus(status);
        });

    /// <summary>Test seam: the generation the next load would supersede.</summary>
    internal long CurrentLoadGeneration
    {
        get
        {
            lock (_loadGate)
            {
                return _loadGeneration;
            }
        }
    }

    /// <summary>
    /// Fetches the page's data and returns the resulting status. Implementations run off the UI
    /// thread and must not touch observable state directly — they publish content mutations
    /// through <see cref="Publish"/> and the final state through the returned status.
    /// </summary>
    protected abstract Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken);

    /// <summary>Marshals a content mutation onto the UI thread.</summary>
    protected void Publish(Action action) => Dispatcher.OnUi(action);

    /// <summary>Standard projection of a non-success gateway outcome into a surface status.</summary>
    protected static SurfaceStatus StatusFor<T>(GatewayResult<T> result) => result.Outcome switch
    {
        GatewayOutcome.Offline => WorkbenchErrorPresenter.OfflineStatus(),
        GatewayOutcome.Rejected => WorkbenchErrorPresenter.ToStatus(result.Error!),
        _ => SurfaceStatus.Ready
    };
}
