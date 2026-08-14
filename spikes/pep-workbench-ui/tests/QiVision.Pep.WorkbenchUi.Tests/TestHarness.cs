using QiVision.Pep.WorkbenchUi.Core.Mvvm;

namespace QiVision.Pep.WorkbenchUi.Tests;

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
