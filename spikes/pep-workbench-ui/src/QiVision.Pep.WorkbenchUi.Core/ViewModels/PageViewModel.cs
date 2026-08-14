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

    /// <summary>Guards <see cref="_loadGeneration"/> and <see cref="_loadCts"/> as one unit.</summary>
    private readonly object _loadGate = new();

    /// <summary>Monotonic load ticket. Only the newest generation may publish a status.</summary>
    private long _loadGeneration;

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
            Dispatcher.OnUi(() => ApplyStatus(value));
        }
    }

    /// <summary>
    /// Writes the field and raises the notifications. Must already be on the UI thread — callers are
    /// responsible for marshalling, which lets an ownership check share one UI callback with the
    /// write it guards.
    /// </summary>
    private void ApplyStatus(SurfaceStatus status)
    {
        if (SetProperty(ref _status, status, nameof(Status)))
        {
            RaisePropertyChanged(nameof(IsLoading));
            RaisePropertyChanged(nameof(HasContent));
        }
    }

    public bool IsLoading => Status.State == UiSurfaceState.Loading;

    public bool HasContent => Status.HasUsableContent;

    /// <summary>
    /// Loads or reloads the page.
    ///
    /// OWNERSHIP RULE: each call takes a monotonically increasing generation under
    /// <see cref="_loadGate"/>, and only the call whose generation is still the newest may write
    /// <see cref="Status"/>. That covers the Loading write, the success write AND the exception
    /// write — a superseded load must not repaint the page for any reason.
    ///
    /// The generation is claimed and the new source installed in ONE critical section. Doing it in
    /// two steps (clear, await the old cancellation, then install) opens a window in which a third
    /// overlapping call can install its source first and then be overwritten by an older one; with
    /// out-of-order completion the page would settle on a stale result.
    ///
    /// Cancellation of the superseded source is requested, but its disposal is left to the call that
    /// created it: that call is the only one awaiting on its token, and disposing another call's
    /// source out from under it makes <c>CancellationTokenSource.Token</c> throw
    /// <see cref="ObjectDisposedException"/> mid-flight.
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

        // Outside the lock on purpose: Cancel runs registered callbacks synchronously on this
        // thread, and running arbitrary callbacks while holding _loadGate would let a slow callback
        // block every other load at its very first statement. Ownership is already established —
        // the generation and the install happened atomically above.
        //
        // Request only, never Dispose: the call that created this source is the one awaiting its
        // token, and disposing it here would make CancellationTokenSource.Token throw
        // ObjectDisposedException in that call mid-flight.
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
            // An unexpected exception is a spike-level defect, not a domain outcome. It is reported
            // as Failed with the type name, never as a fabricated business error — and only if this
            // request still owns the page.
            PublishIfCurrent(generation, new SurfaceStatus(
                UiSurfaceState.Failed,
                headline: "页面加载出现未预期异常",
                detail: $"{exception.GetType().Name}: {exception.Message}",
                retry: UiRetryAffordance.RetrySameRequest));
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
    /// Writes <paramref name="status"/> only while <paramref name="generation"/> is still the newest
    /// load.
    ///
    /// The marshalling, the ownership check AND the write are ONE UI callback. Checking on the
    /// calling thread and then posting the write would reopen the race on the dispatcher queue: the
    /// check would pass, a newer load would start and publish, and the older callback — already
    /// queued with an unconditional write — would then run and repaint the page with a stale result.
    /// Because the check now runs on the UI thread, and every status write runs on that same thread,
    /// no generation change can slip between the check and the write it guards.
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

    /// <summary>Test seam: the generation the next load would claim minus one.</summary>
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
    /// thread and must not touch observable state directly — they publish through the returned
    /// status and through <see cref="Publish"/>.
    /// </summary>
    protected abstract Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken);

    /// <summary>Marshals a content mutation onto the UI thread.</summary>
    protected void Publish(Action action) => Dispatcher.OnUi(action);
}
