using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.ViewModels;

namespace QiVision.Pep.WorkbenchUi.Gallery;

/// <summary>
/// Off-screen render harness.
///
/// WHY THIS EXISTS: a spike that claims a visual result without rendering anything is fabricating
/// evidence. This composes the real shell with the real templates, measures and arranges it, renders
/// through <see cref="RenderTargetBitmap"/>, and writes a PNG per page. No window is shown.
///
/// WHAT IT PROVES: the visual tree builds, resources resolve, templates apply, bindings produce
/// values, and layout completes at a realistic size — for both themes.
///
/// WHAT IT DOES NOT PROVE, and must not be reported as proving:
///   * on-screen appearance on real hardware (DPI, ClearType, GPU compositing all differ);
///   * interactive behaviour: hit-testing, focus traversal, scrolling, hover;
///   * that virtualization is active — an off-screen arrange at a fixed size realizes a different
///     number of containers than a live scroll would.
/// Those remain NOT_VERIFIED until someone runs the app on a display.
/// </summary>
public static class RenderSelfTest
{
    private const int Width = 1600;
    private const int Height = 1000;
    private const double Dpi = 96.0;

    public static int Run(string outputDirectory, string themeSelection = "both")
    {
        var failures = 0;

        var themes = themeSelection switch
        {
            "dark" => new[] { AppTheme.Dark },
            "light" => new[] { AppTheme.Light },
            _ => [AppTheme.Dark, AppTheme.Light]
        };

        try
        {
            // Page titles are Chinese; without this the console mangles the log into replacement
            // characters and the evidence becomes unreadable.
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Directory.CreateDirectory(outputDirectory);

            // The harness opens one window per theme and closes each when done. Under the default
            // OnLastWindowClose, closing the first window starts application shutdown: application
            // resources are torn down, so the second window never lays out (ActualWidth stays 0)
            // and DynamicResource lookups from it throw. Explicit shutdown keeps the app alive
            // across the gap; App.OnStartup calls Shutdown with this method's exit code.
            if (Application.Current is { } application)
            {
                application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            }

            foreach (var theme in themes)
            {
                // Zero latency: the harness must capture settled content, not a spinner.
                var gateway = new MockForgeGateway(MockScenario.Success, TimeSpan.Zero);
                var dispatcher = new WpfUiDispatcher(Dispatcher.CurrentDispatcher);
                var shell = new ShellViewModel(gateway, dispatcher) { Theme = theme };

                ThemeManager.Apply(theme);

                var window = new MainWindow
                {
                    DataContext = shell,
                    Width = Width,
                    Height = Height,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000,
                    ShowActivated = false
                };

                // The window must exist for pack resources and templates to resolve exactly as they
                // do in the real app, so it is shown at an off-screen position rather than skipped.
                window.Show();

                // The root child, not the Window: VisualBrush re-measures whatever it is given, and
                // measuring a Window outside its own layout pass trips an unrecoverable
                // Invariant.FailFast inside Window.GetWindowMinMax.
                var root = (FrameworkElement)window.Content;

                // Without this, Conflict Viewer and Pipeline capture in their legitimate Empty state
                // and the evidence says nothing about their actual content. Driving the same
                // commands a user would gives those two pages something real to render.
                WarmUp(shell);

                for (var index = 0; index < shell.Pages.Count; index++)
                {
                    var page = shell.Pages[index];
                    try
                    {
                        shell.CurrentPage = page;

                        // LoadAsync is invoked explicitly rather than relying on the CurrentPage
                        // setter: assigning the page that is already current raises no change
                        // notification, so page 0 would be captured mid-Loading.
                        _ = page.LoadAsync();
                        PumpUntilIdle(page);

                        // Re-opening the definition discards the previous resolution, which would
                        // leave both this page and the downstream Conflict Viewer with nothing to
                        // draw. Resolving again restores the plan for both.
                        if (page is ProductDesignerViewModel designer)
                        {
                            Pump(() => designer.ResolveCommand.ExecuteAsync());
                        }

                        window.UpdateLayout();
                        PumpUntilIdle(page);

                        // ASCII filename from the ViewModel type: page titles are Chinese, and the
                        // console/filesystem round-trip mangles them into replacement characters.
                        var slug = page.GetType().Name.Replace("ViewModel", string.Empty, StringComparison.Ordinal);
                        var fileName = $"{theme.ToString().ToLowerInvariant()}-{index:D2}-{slug}.png";
                        var path = Path.Combine(outputDirectory, fileName);
                        Capture(root, path);

                        Console.WriteLine($"PASS render {theme}/{slug} -> {fileName} (state={page.Status.State})");
                    }
                    catch (Exception exception)
                    {
                        failures++;
                        Console.Error.WriteLine($"FAIL render {theme}/{page.GetType().Name}: {exception}");
                    }
                }

                window.Close();
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"FAIL render harness: {exception}");
            return 1;
        }

        Console.WriteLine(failures == 0
            ? "Render self-test: all pages composed and rasterized."
            : $"Render self-test: {failures} page(s) failed.");

        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Runs the scripted interaction a reviewer would perform by hand: open the definition, resolve
    /// it, then start and finish one derivation. It uses the same public commands the UI is bound
    /// to — nothing is injected behind the ViewModels' backs.
    /// </summary>
    private static void WarmUp(ShellViewModel shell)
    {
        // Designer: open + resolve, so Conflict Viewer has a closure to draw.
        Pump(() => shell.Designer.LoadAsync());
        Pump(() => shell.Designer.ResolveCommand.ExecuteAsync());

        // Pipeline: start a derivation and let the poll loop run it to a terminal state.
        Pump(() => shell.Pipeline.StartCommand.ExecuteAsync());

        for (var attempt = 0; attempt < 400 && !shell.Pipeline.IsTerminal; attempt++)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Thread.Sleep(10);
        }

        if (!shell.Pipeline.IsTerminal)
        {
            Console.Error.WriteLine(
                $"WARN pipeline did not reach a terminal state during warm-up (state={shell.Pipeline.State}).");
        }
    }

    /// <summary>Starts an async operation and pumps the dispatcher until it completes.</summary>
    private static void Pump(Func<Task> operation)
    {
        var task = operation();

        for (var attempt = 0; attempt < 400 && !task.IsCompleted; attempt++)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Thread.Sleep(5);
        }

        if (task is { IsFaulted: true, Exception: not null })
        {
            throw task.Exception;
        }
    }

    /// <summary>
    /// Drains the dispatcher queue until the page's async load has settled.
    ///
    /// The bound gateway completes synchronously (zero latency), but PageViewModel still marshals
    /// through the dispatcher, so the queue must be pumped or the capture would catch the Loading
    /// state. The iteration cap prevents a hang if a page never settles; a page still Loading at
    /// the cap is captured as-is and its state is printed, so the log stays truthful.
    /// </summary>
    private static void PumpUntilIdle(PageViewModel page)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

            if (!page.IsLoading && attempt > 2)
            {
                // One more drain so the status change that just landed also gets laid out.
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                return;
            }

            Thread.Sleep(10);
        }

        Console.Error.WriteLine($"WARN {page.GetType().Name} still Loading at the pump cap; captured as-is.");
    }

    /// <summary>
    /// Rasterizes an already-arranged element.
    ///
    /// It renders the element DIRECTLY rather than wrapping it in a VisualBrush. A VisualBrush keeps
    /// a live reference to its visual and re-runs layout on a dispatcher callback; once the owning
    /// window is closed, that late callback measures a disconnected tree and throws (or, when handed
    /// a Window, trips an unrecoverable Invariant.FailFast). Render(visual) uses the existing render
    /// data and schedules nothing.
    /// </summary>
    private static void Capture(FrameworkElement element, string path)
    {
        var width = (int)Math.Ceiling(element.ActualWidth);
        var height = (int)Math.Ceiling(element.ActualHeight);

        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException(
                $"Element has no arranged size ({width}x{height}); nothing was laid out.");
        }

        var bitmap = new RenderTargetBitmap(width, height, Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static string Sanitize(string value)
    {
        var characters = value
            .Select(character => char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '-')
            .ToArray();

        return new string(characters).Trim('-');
    }
}
