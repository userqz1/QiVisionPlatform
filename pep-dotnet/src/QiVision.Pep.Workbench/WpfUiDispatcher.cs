using System.Windows.Threading;
using QiVision.Pep.Workbench.Mvvm;

namespace QiVision.Pep.Workbench;

/// <summary>
/// The WPF implementation of <see cref="IUiDispatcher"/>. This class is the entire surface where
/// the ViewModel layer meets the WPF threading model; keeping it this small is what lets every
/// ViewModel and every conformance scenario run without WPF.
/// </summary>
public sealed class WpfUiDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher;

    public WpfUiDispatcher(Dispatcher dispatcher) =>
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    public bool IsOnUiThread => _dispatcher.CheckAccess();

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        // Background priority would let a burst of operation events starve rendering; Normal keeps
        // state updates ordered with input without pre-empting layout.
        _dispatcher.BeginInvoke(DispatcherPriority.Normal, action);
    }

    public async Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        await _dispatcher.InvokeAsync(action, DispatcherPriority.Normal, cancellationToken);
    }
}
