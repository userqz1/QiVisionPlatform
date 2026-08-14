namespace QiVision.Pep.WorkbenchUi.Core.Mvvm;

/// <summary>
/// The ViewModel layer's only way to reach the UI thread.
///
/// It exists so that (a) the rule "background callbacks must marshal back before touching UI state"
/// is expressible and testable without WPF, and (b) a ViewModel can be exercised head-less. The WPF
/// host implements it over <c>System.Windows.Threading.Dispatcher</c>; tests implement it with a
/// recording double that can assert marshalling actually happened.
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

/// <summary>
/// Helpers that make the marshalling rule cheap enough that no ViewModel is tempted to skip it.
/// </summary>
public static class UiDispatcherExtensions
{
    /// <summary>
    /// Runs <paramref name="action"/> immediately when already on the UI thread, otherwise posts it.
    ///
    /// The fast path matters: state changes raised from a UI-thread command continuation must stay
    /// synchronous, or a control's state would lag one frame behind the command that caused it.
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
