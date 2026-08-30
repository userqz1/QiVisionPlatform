using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QiVision.Pep.Workbench.Composition;
using QiVision.Pep.Workbench.Controls;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.UiModels;
using QiVision.Pep.Workbench.ViewModels;
// Aliased, not imported: the QiVision.Pep.Application NAMESPACE would otherwise shadow
// System.Windows.Application, which this harness uses for resources and shutdown mode.
using ForgeHostOptions = QiVision.Pep.Application.ForgeHostOptions;
using WpfApplication = System.Windows.Application;

namespace QiVision.Pep.Workbench;

/// <summary>Machine-checkable outcome of one render-gate run.</summary>
public sealed record RenderGateResult(
    int Failures,
    int PagesRendered,
    int VirtualizationChecks,
    int KeyboardChecks,
    int NegativeControls,
    IReadOnlyList<string> Log);

/// <summary>
/// Off-screen render, virtualization and keyboard-reachability gates for the production Workbench.
///
/// WHAT IT PROVES: the visual tree builds against the REAL gateway and the real templates, resources
/// resolve, bindings produce values, layout completes at a realistic size in both themes; item
/// containers stay bounded on a large list; and every DECLARED required keyboard action is enabled
/// and entered by a real TraversalRequest walk anchored inside the page host.
///
/// WHAT IT DOES NOT PROVE, and must never be reported as proving:
///   * on-screen appearance on real hardware (DPI, ClearType, GPU compositing all differ);
///   * screen-reader announcement order;
///   * pointer interaction and hit-testing;
///   * rendering/scrolling performance under real input.
/// Those stay NOT_VERIFIED until measured on a display.
///
/// Screenshot COUNT is never evidence by itself: the state, keyboard and async behaviour gates in
/// the conformance suite are what carry those claims.
/// </summary>
public static class RenderGates
{
    private const int Width = 1600;
    private const int Height = 1000;
    private const double Dpi = 96.0;

    /// <summary>Realized-container bound for a large list. A realistic viewport shows a few dozen rows.</summary>
    private const int RealizedContainerBound = 200;

    /// <summary>Console entry used by the app's --render-gates switch.</summary>
    public static int Run(string outputDirectory, string themeSelection, string rootPath)
    {
        var result = Measure(outputDirectory, themeSelection, rootPath);
        foreach (var line in result.Log)
        {
            Console.WriteLine(line);
        }

        Console.WriteLine(result.Failures == 0
            ? $"Render gates: {result.PagesRendered} page render(s), {result.VirtualizationChecks} virtualization check(s), " +
              $"{result.KeyboardChecks} keyboard check(s), {result.NegativeControls} negative control(s), 0 failure(s)."
            : $"Render gates: {result.Failures} failure(s).");

        return result.Failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Runs the gates and returns structured counts. Must be called on an STA thread. Uses the real
    /// <see cref="WorkbenchForgeGateway"/> over a Forge Host rooted at <paramref name="rootPath"/> —
    /// there is no mock gateway in the production Workbench.
    /// </summary>
    public static RenderGateResult Measure(string outputDirectory, string themeSelection, string rootPath)
    {
        var log = new List<string>();
        var failures = 0;
        var pages = 0;
        var virtualizationChecks = 0;
        var keyboardChecks = 0;
        var negativeControls = 0;

        var themes = themeSelection switch
        {
            "dark" => new[] { AppTheme.Dark },
            "light" => new[] { AppTheme.Light },
            _ => [AppTheme.Dark, AppTheme.Light]
        };

        WorkbenchHostController? hostController = null;
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Directory.CreateDirectory(outputDirectory);

            EnsureApplicationResources();

            // The harness opens one window per theme and closes each when done. Under the default
            // OnLastWindowClose, closing the first window starts application shutdown and the second
            // window never lays out; explicit shutdown keeps the app alive across the gap.
            if (WpfApplication.Current is { } application)
            {
                application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            }

            hostController = new WorkbenchHostController(CreateHostOptions(rootPath));
            var gateway = new WorkbenchForgeGateway(hostController.Application, hostController, actor: "pep-workbench-gates");
            var dispatcher = new WpfUiDispatcher(Dispatcher.CurrentDispatcher);
            var shell = new ShellViewModel(gateway, dispatcher, new WorkbenchSession(), hostController);

            foreach (var theme in themes)
            {
                // Theme verification is one Workbench session. Reusing the formal Shell preserves
                // the immutable Catalog Snapshot and its already-read Product Component bundles;
                // recreating a Shell per theme would repeat the same public paged read and turn the
                // 1,000-component virtualization probe into a filesystem throughput benchmark.
                // A fresh Window is still constructed below, so every theme resolves and lays out
                // the real templates/resources independently.
                shell.Theme = theme;

                WorkbenchThemeManager.Apply(theme);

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

                var root = (FrameworkElement)window.Content;

                // READ-ONLY warm-up: open the first Definition in the Designer and resolve it, so
                // the Designer, the Dependency/Conflict viewer and the Pipeline's start command have
                // the domain state their declared keyboard actions depend on. Nothing here writes:
                // no save, no derivation, no publish — the gates must be safe to run on a real root.
                WarmUp(shell, gateway);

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

                        if (page is ProductComposer.ProductComposerViewModel composer)
                        {
                            PrepareComposerForKeyboard(composer);
                        }

                        window.UpdateLayout();
                        PumpUntilIdle(page);

                        // ASCII filename from the ViewModel type: page titles are Chinese and the
                        // console/filesystem round-trip mangles them.
                        var slug = page.GetType().Name.Replace("ViewModel", string.Empty, StringComparison.Ordinal);
                        var fileName = $"{theme.ToString().ToLowerInvariant()}-{index:D2}-{slug}.png";
                        Capture(root, Path.Combine(outputDirectory, fileName));
                        pages++;

                        log.Add($"PASS render {theme}/{slug} -> {fileName} (state={page.Status.State})");

                        // Measured evidence runs once, on the light pass: the layout and focus
                        // engines are theme-independent and double-logging would only pad the log.
                        if (theme == AppTheme.Light)
                        {
                            var virtualization = MeasureVirtualization(root, slug, log);
                            failures += virtualization.Failures;
                            virtualizationChecks += virtualization.Checks;

                            var keyboard = MeasurePageKeyboardReachability(window, slug, log);
                            failures += keyboard;
                            keyboardChecks++;
                        }
                    }
                    catch (Exception exception)
                    {
                        failures++;
                        log.Add($"FAIL render {theme}/{page.GetType().Name}: {exception}");
                    }
                }

                // Controlled negatives: the keyboard gate is only trustworthy if it provably fails
                // (a) with the page host severed and (b) with one declared required action degraded.
                if (theme == AppTheme.Light)
                {
                    failures += RunSeveredHostNegativeControl(window, shell, log);
                    failures += RunDegradedMarkNegativeControl(window, shell, log);
                    negativeControls += 2;
                    if (shell.Composer.HasAssembly)
                    {
                        failures += RunComposerDegradedActionNegativeControl(window, shell, log);
                        negativeControls++;
                    }
                }

                window.Close();
            }
        }
        catch (Exception exception)
        {
            log.Add($"FAIL render harness: {exception}");
            failures++;
        }
        finally
        {
            if (hostController is not null)
            {
                hostController.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }

        return new RenderGateResult(failures, pages, virtualizationChecks, keyboardChecks, negativeControls, log);
    }

    private static ForgeHostOptions CreateHostOptions(string rootPath) => new(
        rootPath: rootPath,
        ownerIdentity: "pep-workbench-gates",
        maxConcurrency: 1,
        signalQueueCapacity: 16,
        executionPollInterval: TimeSpan.FromMilliseconds(20),
        recoveryPageSize: 32,
        ownerLeaseDuration: TimeSpan.FromSeconds(30),
        releaseWriterLeaseDuration: TimeSpan.FromSeconds(30),
        cooperativeCancelWindow: TimeSpan.FromSeconds(2),
        shutdownGracePeriod: TimeSpan.FromSeconds(5));

    /// <summary>
    /// Drives the read-only opening moves a reviewer would make by hand: open the first Product
    /// Definition in the Designer, then resolve it. Both go through the same public commands the UI
    /// is bound to, and neither writes: the gates stay safe to run against a real Forge root.
    /// </summary>
    private static void WarmUp(ShellViewModel shell, IWorkbenchGateway gateway)
    {
        var definitions = gateway.ListDefinitionsAsync(null, null, CancellationToken.None)
            .AsTask().GetAwaiter().GetResult();
        if (definitions.Value is not { Items.Count: > 0 } page)
        {
            // The empty-root gate must still exercise the first-create controls. These exact refs
            // are syntactically valid UI input only; no command is executed and no asset is
            // invented or persisted by the gate.
            shell.Composer.ProductId = "mock.first-run";
            shell.Composer.ProductVersion = "0.1.0";
            shell.Composer.CreationCompositionId = "composition.first-run";
            shell.Composer.CreationCompositionVersion = "1.0.0";
            shell.Composer.CreationCompositionDigest = "sha256:" + new string('1', 64);
            shell.Composer.CreationUiCompositionId = "ui.first-run";
            shell.Composer.CreationUiCompositionVersion = "1.0.0";
            shell.Composer.CreationUiCompositionDigest = "sha256:" + new string('2', 64);
            return;
        }

        var first = page.Items[0];
        shell.Designer.SelectDefinition(first.ProductId, first.ProductVersion);
        Pump(() => shell.Designer.LoadAsync());
        Pump(() => shell.Designer.ResolveCommand.ExecuteAsync());

        // The large formal gate root also carries the PEP8 reference Assembly. Open it and prepare
        // every conditional Composer action IN MEMORY so the declarative keyboard audit exercises
        // the real editable state rather than proving only the always-enabled Refresh button.
        shell.Composer.ProductId = "mock.camera-viewer";
        shell.Composer.ProductVersion = "0.1.0";
        Pump(() => shell.Composer.LoadAsync());
        PrepareComposerForKeyboard(shell.Composer);
    }

    private static void PrepareComposerForKeyboard(ProductComposer.ProductComposerViewModel composer)
    {
        if (!composer.HasAssembly) return;

        composer.SelectedCatalogComponent = composer.AvailableComponents.FirstOrDefault();
        if (composer.AddComponentCommand.CanExecute(null)) composer.AddComponentCommand.Execute(null);
        composer.SelectedInstance = composer.Instances.FirstOrDefault();
        if (composer.Instances.Count >= 2)
        {
            composer.NewRelationSource = composer.Instances[0].InstanceId;
            composer.NewRelationTarget = composer.Instances[1].InstanceId;
            if (composer.AddRelationCommand.CanExecute(null)) composer.AddRelationCommand.Execute(null);
            composer.SelectedRelation = composer.Relations.FirstOrDefault();
        }
        composer.SelectedUiPage = composer.UiPages.FirstOrDefault();
        if (composer.SelectedUiPage is not null && composer.SelectedUiPage.Regions.Count == 0 &&
            composer.AddRegionCommand.CanExecute(null))
        {
            composer.AddRegionCommand.Execute(null);
        }
        composer.SelectedUiRegion = composer.SelectedUiPage?.Regions.FirstOrDefault();
        if (composer.SelectedUiRegion is not null && composer.SelectedUiRegion.Widgets.Count == 0 &&
            composer.AddWidgetCommand.CanExecute(null))
        {
            composer.AddWidgetCommand.Execute(null);
        }
        composer.SelectedUiWidget = composer.SelectedUiRegion?.Widgets.FirstOrDefault();
    }

    /// <summary>Starts an async operation and pumps the dispatcher until it completes.</summary>
    private static void Pump(Func<Task> operation)
    {
        var task = operation();

        for (var attempt = 0; attempt < 600 && !task.IsCompleted; attempt++)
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
    /// Rendering is a formal application mode, not an embeddable same-process helper. Requiring an
    /// existing WPF Application keeps its process-wide lifecycle owned by App.OnStartup; the
    /// conformance suite invokes that mode in a child process and verifies its exit result.
    /// </summary>
    private static void EnsureApplicationResources()
    {
        if (WpfApplication.Current is null)
        {
            throw new InvalidOperationException(
                "Render gates require the Workbench --render-gates application mode.");
        }
    }

    /// <summary>
    /// Counts realized item containers against the bound item count for every large ItemsControl on
    /// the page, then scrolls to the middle and re-counts. Virtualization is only real if both
    /// counts stay far below the data size; "the property is set" proves nothing, so this measures.
    /// </summary>
    private static (int Failures, int Checks) MeasureVirtualization(FrameworkElement root, string slug, List<string> log)
    {
        var failures = 0;
        var checks = 0;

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

            // A regression that silently de-virtualizes (a Stack-panelled parent ScrollViewer, or
            // CanContentScroll=false) realizes one container per row and blows this bound.
            var pass = realizedAtTop is > 0 and <= RealizedContainerBound && realizedAtMiddle <= RealizedContainerBound;
            if (!pass)
            {
                failures++;
            }

            checks++;
            log.Add(
                $"{(pass ? "PASS" : "FAIL")} virtualization {slug}/{kind}: realized {realizedAtTop} (top) / " +
                $"{realizedAtMiddle} (mid-scroll) of {total} items (bound {RealizedContainerBound})");
        }

        return (failures, checks);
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
    /// KeyboardAudit.IsRequired, and a genuinely zero-action page states that with
    /// KeyboardAudit.DeclaresNoActions. Deriving expectations from IsEnabled/Focusable/IsTabStop
    /// would let the gate prove itself. An empty runtime set is never an exemption.
    /// </summary>
    private static int MeasurePageKeyboardReachability(Window window, string slug, List<string> log)
    {
        if (window.FindName("PageHost") is not ContentControl host)
        {
            log.Add($"FAIL keyboard {slug}: PageHost anchor is missing from the shell");
            return 1;
        }

        var bodyElements = Descendants(host).OfType<FrameworkElement>().ToList();
        var required = bodyElements
            .Where(element => element.IsVisible)
            .Where(KeyboardAudit.GetIsRequired)
            .ToList();
        var declaresNone = bodyElements.Any(KeyboardAudit.GetDeclaresNoActions);

        if (declaresNone && required.Count > 0)
        {
            log.Add(
                $"FAIL keyboard {slug}: page declares zero required actions but marks " +
                $"{required.Count} control(s) as required — the declarations contradict");
            return 1;
        }

        if (required.Count == 0)
        {
            if (declaresNone)
            {
                log.Add($"PASS keyboard {slug}: page explicitly declares zero required keyboard actions");
                return 0;
            }

            log.Add(
                $"FAIL keyboard {slug}: no KeyboardAudit.IsRequired marks and no explicit " +
                "KeyboardAudit.DeclaresNoActions declaration — an empty runtime set is not an exemption");
            return 1;
        }

        if (!host.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)) ||
            Keyboard.FocusedElement is not DependencyObject first ||
            !IsInside(first, host))
        {
            log.Add(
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
                log.Add($"FAIL keyboard {slug}: traversal escaped the page body at {current.GetType().Name}");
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

        // Assertions against the DECLARED set: a degradation is a loud failure here — it can never
        // shrink the expectation, because the expectation came from the XAML marks.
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
            log.Add(
                $"FAIL keyboard {slug}: {unsatisfied.Count} of {required.Count} required action(s) " +
                $"not keyboard-reachable: {string.Join(", ", unsatisfied.Take(6))}");
            return 1;
        }

        log.Add(
            $"PASS keyboard {slug}: {required.Count}/{required.Count} declared required action(s) " +
            $"enabled and keyboard-entered by real traversal ({visited.Count} in-page stops)");
        return 0;
    }

    /// <summary>
    /// Negative control 1: with the page host disabled, the same probe MUST report a failure.
    /// A gate that cannot fail under a severed page body measures nothing.
    /// </summary>
    private static int RunSeveredHostNegativeControl(Window window, ShellViewModel shell, List<string> log)
    {
        if (window.FindName("PageHost") is not ContentControl host)
        {
            log.Add("FAIL keyboard negative-control: PageHost anchor is missing");
            return 1;
        }

        shell.CurrentPage = shell.Designer;
        window.UpdateLayout();

        host.IsEnabled = false;
        try
        {
            window.UpdateLayout();
            var probe = MeasurePageKeyboardReachability(window, "negative-control(disabled-host)", log);
            if (probe == 0)
            {
                log.Add("FAIL keyboard negative-control: probe still passes with the page host disabled");
                return 1;
            }

            log.Add("PASS keyboard negative-control: disabling the page host makes the probe fail");
            return 0;
        }
        finally
        {
            host.IsEnabled = true;
            window.UpdateLayout();
        }
    }

    /// <summary>
    /// Negative control 2: degrading ONE marked required action (Focusable=false) must fail the
    /// gate. This is exactly the regression a derived expected set cannot see.
    /// </summary>
    private static int RunDegradedMarkNegativeControl(Window window, ShellViewModel shell, List<string> log)
    {
        if (window.FindName("PageHost") is not ContentControl host)
        {
            log.Add("FAIL keyboard degraded-control: PageHost anchor is missing");
            return 1;
        }

        shell.CurrentPage = shell.Designer;
        window.UpdateLayout();

        var marked = Descendants(host)
            .OfType<FrameworkElement>()
            .FirstOrDefault(element => element.IsVisible && KeyboardAudit.GetIsRequired(element));
        if (marked is null)
        {
            log.Add("FAIL keyboard degraded-control: no marked required action found on the Designer page");
            return 1;
        }

        marked.Focusable = false;
        try
        {
            window.UpdateLayout();
            var probe = MeasurePageKeyboardReachability(window, "negative-control(degraded-mark)", log);
            if (probe == 0)
            {
                log.Add($"FAIL keyboard degraded-control: probe still passes with {DescribeElement(marked)} Focusable=False");
                return 1;
            }

            log.Add($"PASS keyboard degraded-control: {DescribeElement(marked)} Focusable=False makes the probe fail");
            return 0;
        }
        finally
        {
            marked.ClearValue(UIElement.FocusableProperty);
            window.UpdateLayout();
        }
    }

    /// <summary>
    /// Negative control 3: the conditional Composer declarations must remain effective after the
    /// real Assembly is loaded. Degrading its save action must be observed by the same page gate.
    /// </summary>
    private static int RunComposerDegradedActionNegativeControl(Window window, ShellViewModel shell, List<string> log)
    {
        if (window.FindName("PageHost") is not ContentControl host)
        {
            log.Add("FAIL keyboard composer-degraded-control: PageHost anchor is missing");
            return 1;
        }

        shell.CurrentPage = shell.Composer;
        PumpUntilIdle(shell.Composer);
        PrepareComposerForKeyboard(shell.Composer);
        window.UpdateLayout();

        var save = Descendants(host)
            .OfType<Button>()
            .FirstOrDefault(button => button.IsVisible && KeyboardAudit.GetIsRequired(button) &&
                                      string.Equals(button.Content?.ToString(), "保存并重开", StringComparison.Ordinal));
        if (save is null)
        {
            log.Add("FAIL keyboard composer-degraded-control: marked Composer save action was not found");
            return 1;
        }

        save.Focusable = false;
        try
        {
            window.UpdateLayout();
            var probe = MeasurePageKeyboardReachability(window, "negative-control(composer-save)", log);
            if (probe == 0)
            {
                log.Add("FAIL keyboard composer-degraded-control: probe still passes with Composer save Focusable=False");
                return 1;
            }

            log.Add("PASS keyboard composer-degraded-control: degrading Composer save makes the probe fail");
            return 0;
        }
        finally
        {
            save.ClearValue(UIElement.FocusableProperty);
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
    /// Drains the dispatcher queue until the page's async load has settled. Every status write goes
    /// through the dispatcher, so the queue must be pumped or the capture would catch Loading. The
    /// iteration cap prevents a hang; a page still Loading at the cap is captured as-is and its
    /// state is printed, so the log stays truthful.
    /// </summary>
    private static void PumpUntilIdle(PageViewModel page)
    {
        // The Composer deliberately reads a 1,000-entry REAL Product Component catalog in the
        // formal stress run. Its file-backed Catalog validates the exact Snapshot before and after
        // every public page, so the ordinary two-second UI warm-up is not a valid completion budget
        // on slower developer disks. Keep pumping the UI dispatcher until that authoritative read
        // settles; this is a conformance budget, not a product latency promise.
        var attemptLimit = page is ProductComposer.ProductComposerViewModel ? 60_000 : 200;
        for (var attempt = 0; attempt < attemptLimit; attempt++)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

            if (!page.IsLoading && attempt > 2)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                return;
            }

            Thread.Sleep(10);
        }

        Console.Error.WriteLine($"WARN {page.GetType().Name} still Loading at the pump cap; captured as-is.");
    }

    /// <summary>
    /// Rasterizes an already-arranged element directly rather than through a VisualBrush: a brush
    /// keeps a live reference and re-runs layout on a later dispatcher callback, which throws once
    /// the owning window is closed.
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
}
