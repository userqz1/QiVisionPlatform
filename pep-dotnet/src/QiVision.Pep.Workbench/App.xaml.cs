using System.IO;
using System.Windows;
// Aliased, not imported: the QiVision.Pep.Application NAMESPACE would otherwise shadow
// System.Windows.Application, which this class derives from.
using ForgeHostOptions = QiVision.Pep.Application.ForgeHostOptions;
using QiVision.Pep.Workbench.Composition;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.UiModels;
using QiVision.Pep.Workbench.ViewModels;

namespace QiVision.Pep.Workbench;

// The generated App.g.cs partial already declares the System.Windows.Application base. It is
// deliberately NOT repeated here: an unqualified `Application` in this assembly resolves to the
// enclosing QiVision.Pep.Application NAMESPACE, not to the WPF type.
public partial class App
{
    private ShellViewModel? _shell;
    private IWorkbenchGateway? _gateway;
    private WorkbenchHostController? _hostController;

    /// <summary>
    /// Bounded wait used at shutdown for the persisted cancel request and for the host's own
    /// bounded stop. Closing the window never claims an operation succeeded or was canceled.
    /// </summary>
    private static readonly TimeSpan ShutdownBoundedWait = TimeSpan.FromSeconds(5);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var arguments = e.Args;

        // --render-gates <dir> [--theme dark|light|both] renders every page off-screen, measures
        // virtualization and keyboard reachability, writes PNGs and exits with the gate result.
        var gateIndex = Array.IndexOf(arguments, "--render-gates");
        if (gateIndex >= 0 && gateIndex + 1 < arguments.Length)
        {
            var themeIndex = Array.IndexOf(arguments, "--theme");
            var themeSelection = themeIndex >= 0 && themeIndex + 1 < arguments.Length
                ? arguments[themeIndex + 1]
                : "both";

            var exitCode = RenderGates.Run(arguments[gateIndex + 1], themeSelection, ResolveRoot(arguments));
            Shutdown(exitCode);
            return;
        }

        var dispatcher = new WpfUiDispatcher(Dispatcher);
        _hostController = new WorkbenchHostController(CreateHostOptions(ResolveRoot(arguments)));
        _gateway = new WorkbenchForgeGateway(_hostController.Application, _hostController, actor: "pep-workbench");

        var session = new WorkbenchSession();
        _shell = new ShellViewModel(_gateway, dispatcher, session, _hostController);

        var window = new MainWindow { DataContext = _shell };
        MainWindow = window;
        window.Closing += OnMainWindowClosing;
        window.Show();

        await _hostController.StartAsync().ConfigureAwait(true);
        _ = _shell.CurrentPage.LoadAsync();
    }

    /// <summary>
    /// Shutdown protocol: cancel the close, run the persisted cancel request and the host's bounded
    /// stop, then close for real. The window closing is never reported as an operation outcome.
    /// </summary>
    private async void OnMainWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (sender is not Window window || _shell is null || _gateway is null)
        {
            return;
        }

        if (_shutdownCompleted)
        {
            return;
        }

        e.Cancel = true;
        try
        {
            await _shell.ShutdownAsync(_gateway, ShutdownBoundedWait).ConfigureAwait(true);
        }
        finally
        {
            _shutdownCompleted = true;
            window.Closing -= OnMainWindowClosing;
            window.Close();
        }
    }

    private bool _shutdownCompleted;

    /// <summary>
    /// Every operational value is supplied here by the hosting process — the options type has no
    /// baked-in defaults and none of these numbers is a contract value.
    /// </summary>
    private static ForgeHostOptions CreateHostOptions(string rootPath) => new(
        rootPath: rootPath,
        ownerIdentity: "pep-workbench",
        maxConcurrency: 2,
        signalQueueCapacity: 64,
        executionPollInterval: TimeSpan.FromMilliseconds(50),
        recoveryPageSize: 64,
        ownerLeaseDuration: TimeSpan.FromSeconds(30),
        releaseWriterLeaseDuration: TimeSpan.FromSeconds(30),
        cooperativeCancelWindow: TimeSpan.FromSeconds(5),
        shutdownGracePeriod: TimeSpan.FromSeconds(10));

    private static string ResolveRoot(string[] arguments)
    {
        var rootIndex = Array.IndexOf(arguments, "--root");
        if (rootIndex >= 0 && rootIndex + 1 < arguments.Length)
        {
            return arguments[rootIndex + 1];
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "QiVision",
            "PepWorkbench",
            "forge");
    }
}
