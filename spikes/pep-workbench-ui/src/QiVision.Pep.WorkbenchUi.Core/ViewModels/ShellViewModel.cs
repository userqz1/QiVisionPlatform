using System.Collections.ObjectModel;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.ViewModels;

public enum AppTheme
{
    Light,
    Dark
}

public enum UiDensity
{
    Compact,
    Default,
    Comfortable
}

/// <summary>
/// AppShell's ViewModel: navigation, theme/density, and the notification centre.
///
/// It deliberately owns no domain state. Which page is current, what theme is applied and what
/// toasts are queued are pure presentation concerns — per Workbench design §7.1 they are explicitly
/// NOT part of the Product Definition and must never be persisted into it.
/// </summary>
public sealed class ShellViewModel : ObservableObject
{
    private PageViewModel _currentPage = null!;
    private AppTheme _theme = AppTheme.Dark;
    private UiDensity _density = UiDensity.Default;
    private bool _isNavigationExpanded = true;

    public ShellViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(dispatcher);

        Dispatcher = dispatcher;

        Designer = new ProductDesignerViewModel(gateway, dispatcher);
        Pipeline = new PipelineViewModel(gateway, dispatcher);

        Pages =
        [
            new DashboardViewModel(gateway, dispatcher),
            new ProductCatalogViewModel(gateway, dispatcher),
            Designer,
            new CapabilityBrowserViewModel(gateway, dispatcher),
            new ConflictViewerViewModel(gateway, dispatcher, Designer),
            Pipeline,
            new PackagingViewModel(gateway, dispatcher),
            new ReleaseCenterViewModel(gateway, dispatcher),
            new BuildRecordViewModel(gateway, dispatcher),
            new StateGalleryViewModel(gateway, dispatcher),
            new ComponentGalleryViewModel(gateway, dispatcher)
        ];

        _currentPage = Pages[0];

        NavigateCommand = new RelayCommand(parameter =>
        {
            if (parameter is PageViewModel page)
            {
                CurrentPage = page;
            }
        });

        ToggleThemeCommand = new RelayCommand(_ =>
            Theme = Theme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark);

        ToggleNavigationCommand = new RelayCommand(_ => IsNavigationExpanded = !IsNavigationExpanded);

        DismissNotificationCommand = new RelayCommand(parameter =>
        {
            if (parameter is NotificationItem item)
            {
                Notifications.Remove(item);
                RaisePropertyChanged(nameof(HasNotifications));
                RaisePropertyChanged(nameof(NotificationCount));
            }
        });
    }

    public IUiDispatcher Dispatcher { get; }

    public IReadOnlyList<PageViewModel> Pages { get; }

    public ProductDesignerViewModel Designer { get; }

    public PipelineViewModel Pipeline { get; }

    public ObservableCollection<NotificationItem> Notifications { get; } = [];

    public RelayCommand NavigateCommand { get; }

    public RelayCommand ToggleThemeCommand { get; }

    public RelayCommand ToggleNavigationCommand { get; }

    public RelayCommand DismissNotificationCommand { get; }

    public PageViewModel CurrentPage
    {
        get => _currentPage;
        set
        {
            if (SetProperty(ref _currentPage, value))
            {
                // Navigation triggers the load; the page itself cancels any in-flight predecessor.
                _ = value.LoadAsync();
            }
        }
    }

    public AppTheme Theme
    {
        get => _theme;
        set => SetProperty(ref _theme, value);
    }

    public UiDensity Density
    {
        get => _density;
        set => SetProperty(ref _density, value);
    }

    public bool IsNavigationExpanded
    {
        get => _isNavigationExpanded;
        set => SetProperty(ref _isNavigationExpanded, value);
    }

    public bool HasNotifications => Notifications.Count > 0;

    public int NotificationCount => Notifications.Count;

    /// <summary>
    /// Raises a notification. Always marshalled: long-running work raises these from a
    /// thread-pool thread, and ObservableCollection is not thread-safe.
    /// </summary>
    public void Notify(string title, string? body, UiLogLevel level, string? correlationId = null)
    {
        Dispatcher.OnUi(() =>
        {
            Notifications.Insert(0, new NotificationItem(
                $"n-{Notifications.Count + 1:D3}",
                title,
                body,
                level,
                MockFixtures.EpochUtc.AddSeconds(Notifications.Count * 7),
                correlationId));

            RaisePropertyChanged(nameof(HasNotifications));
            RaisePropertyChanged(nameof(NotificationCount));
        });
    }
}
