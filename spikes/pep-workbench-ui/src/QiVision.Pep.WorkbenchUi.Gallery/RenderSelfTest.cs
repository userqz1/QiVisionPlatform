using System.IO;
using System.Windows;
using System.Windows.Automation;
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
///   * keyboard traversal — the required actions DECLARED in page XAML (KeyboardAudit.IsRequired)
///     are each asserted enabled/focusable/tab-stop and present in a real TraversalRequest visited
///     set (see MeasurePageKeyboardReachability).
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
                            failures += MeasurePageKeyboardReachability(window, slug);
                        }
                    }
                    catch (Exception exception)
                    {
                        failures++;
                        Console.Error.WriteLine($"FAIL render {theme}/{page.GetType().Name}: {exception}");
                    }
                }

                // Controlled negatives: the keyboard gate is only trustworthy if it provably fails
                // (a) with the page host severed and (b) with one declared required action
                // degraded. Run once, on a page known to carry marked actions.
                if (theme == AppTheme.Light)
                {
                    failures += RunKeyboardNegativeControl(window, shell);
                    failures += RunMarkedDegradationNegativeControl(window, shell);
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
    /// Page-body keyboard reachability gate.
    ///
    /// The traversal is anchored INSIDE the named PageHost and every visited element is verified to
    /// stay inside it, so shell chrome (navigation rail, page header, status strip) can never
    /// satisfy the claim.
    ///
    /// The required set is DECLARED, not derived: page XAML marks each must-reach control with
    /// <c>KeyboardAudit.IsRequired</c>, and genuinely read-only pages state that fact with
    /// <c>KeyboardAudit.DeclaresNoActions</c> on the template root. Deriving expectations from
    /// IsEnabled/Focusable/IsTabStop would let the gate prove itself — degrading a control would
    /// silently shrink the expected set and still pass. An empty runtime set is never an exemption.
    ///
    /// Per marked control the gate asserts: IsEnabled holds, and the control's keyboard entry is
    /// real — either the control is its own tab stop (Focusable + IsTabStop) and appears in the
    /// TraversalRequest visited set, or (for item-hosting controls whose WPF framework metadata
    /// deliberately defaults IsTabStop=false: ListBox, DataGrid — one tab group, the focused
    /// ITEM is the entry) a visited stop lies strictly inside it. Either way a degraded control
    /// fails loudly: it stops being reachable, it never shrinks the expectation.
    /// Sensitivity is proven each run by <see cref="RunKeyboardNegativeControl"/> (severed host)
    /// and <see cref="RunMarkedDegradationNegativeControl"/> (degraded marked control).
    /// </summary>
    private static int MeasurePageKeyboardReachability(Window window, string slug)
    {
        if (window.FindName("PageHost") is not ContentControl host)
        {
            Console.WriteLine($"FAIL keyboard {slug}: PageHost anchor is missing from the shell");
            return 1;
        }

        var bodyElements = Descendants(host).OfType<FrameworkElement>().ToList();
        var required = bodyElements
            .Where(element => element.IsVisible)
            .Where(Controls.KeyboardAudit.GetIsRequired)
            .ToList();
        var declaresNone = bodyElements.Any(Controls.KeyboardAudit.GetDeclaresNoActions);

        if (declaresNone && required.Count > 0)
        {
            Console.WriteLine(
                $"FAIL keyboard {slug}: page declares zero required actions but marks " +
                $"{required.Count} control(s) as required — the declarations contradict");
            return 1;
        }

        if (required.Count == 0)
        {
            if (declaresNone)
            {
                Console.WriteLine($"PASS keyboard {slug}: page explicitly declares zero required keyboard actions");
                return 0;
            }

            Console.WriteLine(
                $"FAIL keyboard {slug}: no KeyboardAudit.IsRequired marks and no explicit " +
                "KeyboardAudit.DeclaresNoActions declaration — an empty runtime set is not an exemption");
            return 1;
        }

        if (!host.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)) ||
            Keyboard.FocusedElement is not DependencyObject first ||
            !IsInside(first, host))
        {
            Console.WriteLine(
                $"FAIL keyboard {slug}: focus cannot enter the page body " +
                $"({required.Count} required action(s) declared)");
            return 1;
        }

        var visited = new HashSet<IInputElement>();
        var current = Keyboard.FocusedElement;
        for (var step = 0; step < 512 && current is not null; step++)
        {
            if (current is DependencyObject dependency && !IsInside(dependency, host))
            {
                Console.WriteLine($"FAIL keyboard {slug}: traversal escaped the page body at {current.GetType().Name}");
                return 1;
            }

            if (!visited.Add(current))
            {
                break; // the PageHost tab cycle closed
            }

            if (current is FrameworkElement element &&
                !element.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)))
            {
                break;
            }

            current = Keyboard.FocusedElement;
        }

        // Assertions against the DECLARED set: any degradation is a loud failure here — it can
        // never shrink the expectation, because the expectation came from the XAML marks.
        var unsatisfied = new List<string>();
        foreach (var element in required)
        {
            if (!element.IsEnabled)
            {
                unsatisfied.Add($"{DescribeElement(element)}[IsEnabled=False]");
                continue;
            }

            if (element.Focusable && KeyboardNavigation.GetIsTabStop(element))
            {
                if (!visited.Contains(element))
                {
                    unsatisfied.Add($"{DescribeElement(element)}[own tab stop, not in visited set]");
                }

                continue;
            }

            // Item-hosting controls: WPF metadata defaults ListBox/DataGrid to IsTabStop=false —
            // the whole control is one tab group and the focused ITEM is the keyboard entry. The
            // entry must still be real: a visited stop strictly inside the marked control.
            var entered = visited
                .OfType<DependencyObject>()
                .Any(stop => !ReferenceEquals(stop, element) && IsInside(stop, element));
            if (!entered)
            {
                unsatisfied.Add(
                    $"{DescribeElement(element)}[Focusable={element.Focusable}," +
                    $"IsTabStop={KeyboardNavigation.GetIsTabStop(element)},no visited stop inside]");
            }
        }

        if (unsatisfied.Count > 0)
        {
            Console.WriteLine(
                $"FAIL keyboard {slug}: {unsatisfied.Count} of {required.Count} required action(s) " +
                $"not keyboard-reachable: {string.Join(", ", unsatisfied.Take(6))}");
            return 1;
        }

        Console.WriteLine(
            $"PASS keyboard {slug}: {required.Count}/{required.Count} declared required action(s) " +
            $"enabled and keyboard-entered by real traversal ({visited.Count} in-page stops)");
        return 0;
    }

    /// <summary>
    /// Proves the gate can fail: with the page host disabled, the same probe must report a failure.
    /// A gate that cannot fail under a severed page body measures nothing.
    /// </summary>
    private static int RunKeyboardNegativeControl(Window window, ShellViewModel shell)
    {
        if (window.FindName("PageHost") is not ContentControl host)
        {
            Console.WriteLine("FAIL keyboard negative-control: PageHost anchor is missing");
            return 1;
        }

        var designer = shell.Pages.OfType<ProductDesignerViewModel>().FirstOrDefault();
        if (designer is null)
        {
            Console.WriteLine("FAIL keyboard negative-control: no Product Designer page to manipulate");
            return 1;
        }

        shell.CurrentPage = designer;
        window.UpdateLayout();

        host.IsEnabled = false;
        try
        {
            window.UpdateLayout();
            var probeResult = MeasurePageKeyboardReachability(window, "negative-control(disabled-host)");
            if (probeResult == 0)
            {
                Console.WriteLine("FAIL keyboard negative-control: probe still passes with the page host disabled");
                return 1;
            }

            Console.WriteLine("PASS keyboard negative-control: disabling the page host makes the probe fail");
            return 0;
        }
        finally
        {
            host.IsEnabled = true;
            window.UpdateLayout();
        }
    }

    /// <summary>
    /// Second controlled negative: degrading ONE marked required action (Focusable=false) must fail
    /// the gate. This is exactly the regression the derived expected set could not see — the control
    /// dropped out of the expectation and the probe still passed. Against the declared set it must
    /// be a loud failure.
    /// </summary>
    private static int RunMarkedDegradationNegativeControl(Window window, ShellViewModel shell)
    {
        if (window.FindName("PageHost") is not ContentControl host)
        {
            Console.WriteLine("FAIL keyboard degraded-control: PageHost anchor is missing");
            return 1;
        }

        var designer = shell.Pages.OfType<ProductDesignerViewModel>().FirstOrDefault();
        if (designer is null)
        {
            Console.WriteLine("FAIL keyboard degraded-control: no Product Designer page to manipulate");
            return 1;
        }

        shell.CurrentPage = designer;
        window.UpdateLayout();

        var marked = Descendants(host)
            .OfType<FrameworkElement>()
            .FirstOrDefault(element => element.IsVisible && Controls.KeyboardAudit.GetIsRequired(element));
        if (marked is null)
        {
            Console.WriteLine("FAIL keyboard degraded-control: no marked required action found on the Designer page");
            return 1;
        }

        marked.Focusable = false;
        try
        {
            window.UpdateLayout();
            var probeResult = MeasurePageKeyboardReachability(window, "negative-control(degraded-marked)");
            if (probeResult == 0)
            {
                Console.WriteLine(
                    $"FAIL keyboard degraded-control: probe still passes with {DescribeElement(marked)} Focusable=False");
                return 1;
            }

            Console.WriteLine(
                $"PASS keyboard degraded-control: {DescribeElement(marked)} Focusable=False makes the probe fail");
            return 0;
        }
        finally
        {
            marked.ClearValue(UIElement.FocusableProperty);
            window.UpdateLayout();
        }
    }

    private static bool IsInside(DependencyObject element, DependencyObject host)
    {
        for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current == host)
            {
                return true;
            }
        }

        return false;
    }

    private static string DescribeElement(FrameworkElement element) =>
        string.IsNullOrEmpty(AutomationProperties.GetName(element))
            ? element.GetType().Name
            : $"{element.GetType().Name}({AutomationProperties.GetName(element)})";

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
