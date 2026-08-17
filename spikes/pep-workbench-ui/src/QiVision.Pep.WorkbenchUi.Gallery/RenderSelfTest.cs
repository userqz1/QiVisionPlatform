using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
///   * hit-testing, hover and real-hardware scrolling feel.
///
/// Two things HAVE been promoted from NOT_VERIFIED to measured, because a shown (off-screen) window
/// runs the real layout and focus engines:
///   * virtualization — realized item containers are counted against the bound item count, before
///     and after a programmatic scroll (see MeasureVirtualization);
///   * keyboard traversal — focus is moved with real TraversalRequests and the distinct visited
///     elements are counted (see MeasureKeyboardTraversal).
/// On-screen appearance and pointer interaction remain NOT_VERIFIED until run on a display.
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

                        // Measured evidence runs once, on the light pass: the layout and focus
                        // engines are theme-independent, and double-logging would only pad the log.
                        if (theme == AppTheme.Light)
                        {
                            failures += MeasureVirtualization(root, slug);
                            failures += MeasureKeyboardTraversal(window, root, slug);
                        }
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
    /// Counts realized item containers against the bound item count for every large ItemsControl on
    /// the page, then scrolls to the middle and re-counts. Virtualization is only real if both
    /// counts stay far below the data size; "the property is set" proves nothing, so this measures.
    /// </summary>
    private static int MeasureVirtualization(FrameworkElement root, string slug)
    {
        var failures = 0;
        foreach (var itemsControl in Descendants(root).OfType<ItemsControl>())
        {
            var total = itemsControl.Items.Count;
            if (total < 500)
            {
                continue;
            }

            var kind = itemsControl.GetType().Name;
            var realizedAtTop = CountRealized(itemsControl);

            var scroller = Descendants(itemsControl).OfType<ScrollViewer>().FirstOrDefault();
            var realizedAtMiddle = realizedAtTop;
            if (scroller is not null && scroller.ScrollableHeight > 0)
            {
                scroller.ScrollToVerticalOffset(scroller.ScrollableHeight / 2);
                itemsControl.UpdateLayout();
                realizedAtMiddle = CountRealized(itemsControl);
                scroller.ScrollToVerticalOffset(0);
                itemsControl.UpdateLayout();
            }

            // A realistic viewport shows a few dozen rows; 200 leaves generous slack for the
            // recycling buffer while still failing loudly if a panel silently de-virtualizes
            // (the classic causes: a Stack-panelled parent ScrollViewer or CanContentScroll=false).
            const int bound = 200;
            var pass = realizedAtTop is > 0 and <= bound && realizedAtMiddle <= bound;
            if (!pass)
            {
                failures++;
            }

            Console.WriteLine(
                $"{(pass ? "PASS" : "FAIL")} virtualization {slug}/{kind}: realized {realizedAtTop} (top) / " +
                $"{realizedAtMiddle} (mid-scroll) of {total} items (bound {bound})");
        }

        return failures;
    }

    private static int CountRealized(ItemsControl itemsControl)
    {
        var generator = itemsControl.ItemContainerGenerator;
        var realized = 0;
        for (var index = 0; index < itemsControl.Items.Count; index++)
        {
            if (generator.ContainerFromIndex(index) is not null)
            {
                realized++;
            }
        }

        return realized;
    }

    /// <summary>
    /// Walks keyboard focus with real TraversalRequests — the same engine Tab uses — and counts the
    /// distinct elements visited before the cycle closes. A page whose interactive controls cannot
    /// be reached this way is keyboard-broken no matter what its styles promise.
    /// </summary>
    private static int MeasureKeyboardTraversal(Window window, FrameworkElement root, string slug)
    {
        var moved = root.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        if (!moved)
        {
            Console.WriteLine($"FAIL keyboard {slug}: no element accepts initial keyboard focus");
            return 1;
        }

        var visited = new HashSet<IInputElement>();
        var first = Keyboard.FocusedElement;
        var current = first;
        for (var step = 0; step < 128 && current is not null; step++)
        {
            if (!visited.Add(current))
            {
                break; // cycle closed
            }

            if (current is FrameworkElement element &&
                !element.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)))
            {
                break;
            }

            current = Keyboard.FocusedElement;
        }

        // Every page carries at least the navigation rail (11 entries) plus its own controls, so a
        // healthy traversal always visits a double-digit number of stops.
        var pass = visited.Count >= 10;
        Console.WriteLine(
            $"{(pass ? "PASS" : "FAIL")} keyboard {slug}: traversal visited {visited.Count} distinct stops " +
            $"(first: {first?.GetType().Name})");
        return pass ? 0 : 1;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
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
