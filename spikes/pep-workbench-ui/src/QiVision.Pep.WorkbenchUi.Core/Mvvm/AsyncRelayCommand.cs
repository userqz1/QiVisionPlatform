using System.Windows.Input;

namespace QiVision.Pep.WorkbenchUi.Core.Mvvm;

/// <summary>
/// Cancellable async command.
///
/// Contract this type guarantees, and that the test runner asserts:
///   * <see cref="Execute"/> never blocks the caller. It starts the work and returns; it never
///     calls .Wait(), .Result or .GetAwaiter().GetResult().
///   * Only one execution at a time. While running, CanExecute is false, so a double-click cannot
///     start a second derivation.
///   * A <see cref="CancellationToken"/> is always supplied to the operation, and
///     <see cref="Cancel"/> requests it. OperationCanceledException is a normal outcome, not a fault.
///   * All state mutation is marshalled through <see cref="IUiDispatcher"/>.
///   * Faults are surfaced through <see cref="ExecutionFaulted"/>. They are never swallowed —
///     a silently dropped exception would let a button look like it worked.
/// </summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<CancellationToken, Task> _execute;
    private readonly Func<bool>? _canExecute;
    private readonly IUiDispatcher _dispatcher;

    private CancellationTokenSource? _cts;
    private bool _isRunning;

    public AsyncRelayCommand(
        IUiDispatcher dispatcher,
        Func<CancellationToken, Task> execute,
        Func<bool>? canExecute = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    /// <summary>Raised on the UI thread when an execution faults. Hosts surface it as an ErrorBanner.</summary>
    public event EventHandler<Exception>? ExecutionFaulted;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (_isRunning == value)
            {
                return;
            }

            _isRunning = value;
            RaiseCanExecuteChanged();
        }
    }

    /// <summary>True when a cancellation has been requested but the operation has not yet unwound.</summary>
    public bool IsCancellationRequested => _cts?.IsCancellationRequested ?? false;

    public bool CanExecute(object? parameter) => !IsRunning && (_canExecute?.Invoke() ?? true);

    public void Execute(object? parameter) => _ = ExecuteAsync();

    /// <summary>
    /// Awaitable entry point. The View calls <see cref="Execute"/>; tests call this so they can
    /// deterministically await completion instead of polling.
    /// </summary>
    public async Task ExecuteAsync()
    {
        if (!CanExecute(null))
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _cts = cts;
        IsRunning = true;

        try
        {
            await _execute(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Requested cancellation is a normal terminal outcome, not a fault. The ViewModel is
            // responsible for showing cancel_requested / canceled; the command stays quiet.
        }
        catch (Exception exception)
        {
            _dispatcher.OnUi(() => ExecutionFaulted?.Invoke(this, exception));
        }
        finally
        {
            _cts = null;
            cts.Dispose();
            _dispatcher.OnUi(() => IsRunning = false);
        }
    }

    /// <summary>
    /// Requests cancellation. Per Application Contract §4.3 this only *requests*: the ViewModel must
    /// not display a terminal "canceled" until the engine confirms it.
    /// </summary>
    public void Cancel()
    {
        var cts = _cts;
        if (cts is { IsCancellationRequested: false })
        {
            cts.Cancel();
        }
    }

    public void RaiseCanExecuteChanged() =>
        _dispatcher.OnUi(() => CanExecuteChanged?.Invoke(this, EventArgs.Empty));
}

/// <summary>Synchronous command for pure presentation actions (navigate, expand, toggle theme).</summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => _execute(parameter);

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
