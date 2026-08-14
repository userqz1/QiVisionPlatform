using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.Presentation;
using QiVision.Pep.WorkbenchUi.Core.ViewModels;

namespace QiVision.Pep.WorkbenchUi.Tests;

/// <summary>
/// A page whose load body the test supplies, so overlapping loads can be completed in a chosen
/// order instead of racing the scheduler. The body receives a 1-based call index.
/// </summary>
public sealed class ProbePageViewModel : PageViewModel
{
    private readonly Func<int, CancellationToken, Task<SurfaceStatus>> _body;
    private int _callCount;

    public ProbePageViewModel(
        IForgeGateway gateway,
        IUiDispatcher dispatcher,
        Func<int, CancellationToken, Task<SurfaceStatus>> body)
        : base(gateway, dispatcher) =>
        _body = body ?? throw new ArgumentNullException(nameof(body));

    public override string Title => "probe";

    public override string NavigationGlyph => "?";

    /// <summary>How many times <see cref="LoadCoreAsync"/> has been entered.</summary>
    public int CallCount => Volatile.Read(ref _callCount);

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken) =>
        _body(Interlocked.Increment(ref _callCount), cancellationToken);
}

/// <summary>Assertion helpers. Failures throw; the runner turns them into FAIL lines.</summary>
public static class Check
{
    public static void True(bool condition, string because)
    {
        if (!condition)
        {
            throw new InvalidOperationException(because);
        }
    }

    public static void Equal<T>(T expected, T actual, string because)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{because} (expected '{expected}', got '{actual}')");
        }
    }

    public static void NotEqual<T>(T unexpected, T actual, string because)
    {
        if (EqualityComparer<T>.Default.Equals(unexpected, actual))
        {
            throw new InvalidOperationException($"{because} (both were '{actual}')");
        }
    }
}

/// <summary>
/// Test double for <see cref="IUiDispatcher"/>.
///
/// It records whether a state change arrived already on the "UI thread" or had to be posted, which
/// is what lets the suite assert the marshalling rule rather than take it on trust. Posted work runs
/// immediately so tests stay deterministic — the assertion is about WHICH PATH was taken, not about
/// timing.
/// </summary>
/// <summary>
/// A dispatcher that QUEUES callbacks instead of running them, and lets the test choose the order in
/// which they run.
///
/// <see cref="RecordingDispatcher"/> runs everything inline, which hides any defect that depends on
/// a callback landing later than the code that queued it — and the real WPF dispatcher always lands
/// later. This double makes that gap observable and controllable.
///
/// It never reports itself as the UI thread, so every write takes the posting path.
/// </summary>
public sealed class QueuedDispatcher : IUiDispatcher
{
    private readonly List<Action?> _queue = [];

    public bool IsOnUiThread => false;

    /// <summary>Callbacks queued so far, including ones already run.</summary>
    public int Count
    {
        get { lock (_queue) { return _queue.Count; } }
    }

    /// <summary>Callbacks queued but not yet run.</summary>
    public int PendingCount
    {
        get { lock (_queue) { return _queue.Count(action => action is not null); } }
    }

    public void Post(Action action)
    {
        lock (_queue)
        {
            _queue.Add(action);
        }
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        Post(action);
        return Task.CompletedTask;
    }

    /// <summary>Runs the callback queued at <paramref name="index"/>, out of order if the test says so.</summary>
    public void Run(int index)
    {
        Action? action;
        lock (_queue)
        {
            action = _queue[index];
            _queue[index] = null;
        }

        action?.Invoke();
    }

    /// <summary>Runs every callback not yet run, oldest first.</summary>
    public void RunAllRemaining()
    {
        while (true)
        {
            Action? action = null;
            lock (_queue)
            {
                for (var i = 0; i < _queue.Count; i++)
                {
                    if (_queue[i] is null)
                    {
                        continue;
                    }

                    action = _queue[i];
                    _queue[i] = null;
                    break;
                }
            }

            if (action is null)
            {
                return;
            }

            action();
        }
    }
}

public sealed class RecordingDispatcher : IUiDispatcher
{
    private readonly int _uiThreadId;

    public RecordingDispatcher(bool pretendCallerIsUiThread = true) =>
        _uiThreadId = pretendCallerIsUiThread ? Environment.CurrentManagedThreadId : -1;

    /// <summary>Number of callbacks that had to be marshalled because the caller was off-thread.</summary>
    public int PostedCount { get; private set; }

    /// <summary>Number of callbacks that ran inline because the caller was already on the UI thread.</summary>
    public int InlineCount { get; private set; }

    public bool IsOnUiThread => Environment.CurrentManagedThreadId == _uiThreadId;

    public void Post(Action action)
    {
        PostedCount++;
        action();
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        PostedCount++;
        action();
        return Task.CompletedTask;
    }

    /// <summary>Counts an inline execution. Called from the OnUi fast path via instrumentation.</summary>
    public void NoteInline() => InlineCount++;
}

/// <summary>
/// A dispatcher that reports it is NEVER on the UI thread, so every single state write must be
/// posted. Used to prove no code path bypasses marshalling.
/// </summary>
public sealed class AlwaysOffThreadDispatcher : IUiDispatcher
{
    private readonly List<string> _posts = [];

    public IReadOnlyList<string> Posts => _posts;

    public int PostedCount { get; private set; }

    public bool IsOnUiThread => false;

    public void Post(Action action)
    {
        PostedCount++;
        _posts.Add(Environment.StackTrace.Split('\n').Length.ToString());
        action();
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        Post(action);
        return Task.CompletedTask;
    }
}
