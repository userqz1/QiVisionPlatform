namespace QiVision.Pep.Workbench.Mvvm;

/// <summary>
/// The ViewModel layer's only way to reach the UI thread.
///
/// It exists so that (a) the rule "background callbacks must marshal back before touching UI state"
/// is expressible and testable without WPF, and (b) every ViewModel can be exercised head-less.
/// The WPF host implements it over <c>System.Windows.Threading.Dispatcher</c>; the conformance
/// suite implements it with recording/queueing doubles that make marshalling and callback ordering
/// observable.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>True when the calling thread is the UI thread.</summary>
    bool IsOnUiThread { get; }

    /// <summary>Queues <paramref name="action"/> onto the UI thread and returns without waiting.</summary>
    void Post(Action action);

    /// <summary>Queues <paramref name="action"/> onto the UI thread and awaits its completion.</summary>
    Task InvokeAsync(Action action, CancellationToken cancellationToken = default);
}

public static class UiDispatcherExtensions
{
    /// <summary>
    /// Runs <paramref name="action"/> immediately when already on the UI thread, otherwise posts it.
    /// The fast path keeps state changes raised from a UI-thread command continuation synchronous,
    /// so a control's state never lags one frame behind the command that caused it.
    /// </summary>
    public static void OnUi(this IUiDispatcher dispatcher, Action action)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(action);

        if (dispatcher.IsOnUiThread)
        {
            action();
            return;
        }

        dispatcher.Post(action);
    }
}
