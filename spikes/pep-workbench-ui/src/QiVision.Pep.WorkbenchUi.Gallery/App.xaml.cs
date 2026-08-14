using System.Windows;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.ViewModels;

namespace QiVision.Pep.WorkbenchUi.Gallery;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // --render-selftest <dir> renders every page off-screen to PNG and exits. It exists so the
        // spike can produce real visual evidence on a machine where nobody is watching the screen,
        // instead of claiming a look that was never rendered.
        var arguments = e.Args;
        var selfTestIndex = Array.IndexOf(arguments, "--render-selftest");
        if (selfTestIndex >= 0 && selfTestIndex + 1 < arguments.Length)
        {
            var themeIndex = Array.IndexOf(arguments, "--theme");
            var themeSelection = themeIndex >= 0 && themeIndex + 1 < arguments.Length
                ? arguments[themeIndex + 1]
                : "both";

            var exitCode = RenderSelfTest.Run(arguments[selfTestIndex + 1], themeSelection);
            Shutdown(exitCode);
            return;
        }

        var dispatcher = new WpfUiDispatcher(Dispatcher);

        // A visible latency makes the Loading state real rather than theoretical. Data content is
        // unaffected by it, so determinism holds.
        var gateway = new MockForgeGateway(MockScenario.Success, TimeSpan.FromMilliseconds(220));
        var shell = new ShellViewModel(gateway, dispatcher);

        var window = new MainWindow { DataContext = shell };
        MainWindow = window;
        window.Show();

        _ = shell.CurrentPage.LoadAsync();
    }
}
