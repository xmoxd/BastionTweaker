using System.Collections.Specialized;
using Bastion.App.Services;
using Bastion.Core.Enums;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace Bastion.App.Views;

/// <summary>
/// The main window: a Mica backdrop, the custom title bar and the navigation pane, with
/// the pages shown in its frame. It opens at 1280 by 800, the size the design uses.
/// </summary>
public sealed partial class ShellWindow : Window
{
    #region Constants
    private const int DesignWidth = 1280;
    private const int DesignHeight = 800;
    private const string IconFile = @"Assets\Bastion.ico";
    private const char TagSeparator = '|';
    #endregion

    #region Fields
    private readonly NavigationService navigation;
    private readonly OptionalFeatureRunner features;
    private readonly LaunchRequest launch;
    private bool isSyncingSelection;
    private bool isLoaded;
    private AppPage? pendingPage;
    private object? pendingParameter;
    #endregion

    #region Properties
    public ShellViewModel ViewModel { get; }

    public StartupNoticesViewModel Notices { get; }

    public NotificationHistoryViewModel History { get; }
    #endregion

    public ShellWindow(ShellViewModel viewModel, StartupNoticesViewModel notices, NotificationHistoryViewModel history, NavigationService navigation, OptionalFeatureRunner features, LaunchRequest launch)
    {
        ViewModel = viewModel;
        Notices = notices;
        History = history;
        this.navigation = navigation;
        this.features = features;
        this.launch = launch;
        InitializeComponent();

        Title = viewModel.Title;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(ShellTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Join(AppContext.BaseDirectory, IconFile));

        navigation.Attach(ContentFrame);
        navigation.Navigated += OnNavigated;
        RootGrid.Loaded += OnRootLoaded;
        notices.Notices.CollectionChanged += OnNoticesChanged;
    }

    #region Public Methods
    /// <summary>
    /// Shows the window again from the notification area or a second copy's launch, in
    /// front, at <paramref name="page"/> when one is given. Before the window has loaded,
    /// the page waits for it.
    /// </summary>
    public void Bring(AppPage? page, object? parameter)
    {
        if (!isLoaded)
        {
            pendingPage = page ?? pendingPage;
            pendingParameter = parameter;
        }

        AppWindow.Show();

        if (AppWindow.Presenter is OverlappedPresenter presenter && presenter.State == OverlappedPresenterState.Minimized)
            presenter.Restore();

        Activate();

        if (isLoaded && page != null)
            navigation.NavigateTo(page.Value, parameter);
    }

    /// <summary>
    /// Opens Notification history under the bell, once the window can show it.
    /// </summary>
    public void OpenNotifications()
    {
        if (isLoaded)
        {
            NotificationsFlyout.ShowAt(NotificationsBell);
            return;
        }

        RootGrid.Loaded += OnRootLoadedOpenNotifications;
    }

    /// <summary>
    /// Hides the window: Bastion keeps running in the notification area.
    /// </summary>
    public void HideToTray()
    {
        AppWindow.Hide();
    }
    #endregion

    #region Private Methods
    private void SizeToDesign()
    {
        double scale = RootGrid.XamlRoot?.RasterizationScale ?? 1d;
        AppWindow.Resize(new SizeInt32((int)Math.Round(DesignWidth * scale), (int)Math.Round(DesignHeight * scale)));
    }

    /// <summary>
    /// The tweak check runs off the UI thread like every optional part; the count it finds
    /// goes to the navigation badge only back here, on the UI thread, because WinUI refuses
    /// a change from any other.
    /// </summary>
    private async Task CheckTweaksAsync()
    {
        int count = 0;

        if (await features.RunAsync(OptionalFeature.TweakChecks, async () => count = await ViewModel.CountDriftAsync(CancellationToken.None), CancellationToken.None))
            ViewModel.ResetTweakCount = count;
    }

    private NavigationViewItem? FindItem(AppPage page)
    {
        if (page == AppPage.Settings)
            return ShellNavigationView.SettingsItem as NavigationViewItem;

        string tag = AppSections.NavigationItem(page).ToString();
        return ShellNavigationView.MenuItems.Concat(ShellNavigationView.FooterMenuItems).OfType<NavigationViewItem>().FirstOrDefault(item => string.Equals(item.Tag as string, tag, StringComparison.Ordinal));
    }

    /// <summary>
    /// Shows the title and tabs of the item <paramref name="page"/> belongs to, with its tab
    /// selected. Clean's two first tabs are the same page, told apart by the parameter.
    /// </summary>
    private void ShowSection(AppPage page, object? parameter)
    {
        AppSection section = AppSections.Section(page);
        CleanHeader.Visibility = section == AppSection.Clean ? Visibility.Visible : Visibility.Collapsed;
        AppsHeader.Visibility = section == AppSection.Apps ? Visibility.Visible : Visibility.Collapsed;
        OptimizeHeader.Visibility = section == AppSection.Optimize ? Visibility.Visible : Visibility.Collapsed;

        SelectorBar? tabs = section switch
        {
            AppSection.Clean => CleanTabs,
            AppSection.Apps => AppsTabs,
            AppSection.Optimize => OptimizeTabs,
            _ => null
        };

        if (tabs == null)
            return;

        string tag = page.ToString();

        if (page == AppPage.Clean)
            tag += TagSeparator + (string.Equals(parameter as string, NavigationParameters.LargeFiles, StringComparison.Ordinal) ? NavigationParameters.LargeFiles : NavigationParameters.CleanUp);

        tabs.SelectedItem = tabs.Items.FirstOrDefault(item => string.Equals(item.Tag as string, tag, StringComparison.Ordinal));
    }
    #endregion

    #region Event Handlers
    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnRootLoaded;
        SizeToDesign();
        isLoaded = true;
        navigation.NavigateTo(pendingPage ?? launch.Page ?? AppPage.Home, pendingParameter);
        pendingParameter = null;
        Notices.Start();
        _ = CheckTweaksAsync();
    }

    private void OnRootLoadedOpenNotifications(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnRootLoadedOpenNotifications;
        DispatcherQueue.TryEnqueue(() => NotificationsFlyout.ShowAt(NotificationsBell));
    }

    /// <summary>
    /// The settings link opens a page, so the history closes first.
    /// </summary>
    private void OnNotificationSettingsClick(object sender, RoutedEventArgs e)
    {
        NotificationsFlyout.Hide();
    }

    private void OnNoticesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        NoticeList.Visibility = Notices.Notices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnNoticeClosed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (sender.DataContext is StartupNoticeViewModel notice)
            Notices.Dismiss(notice);
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (isSyncingSelection)
            return;

        if (args.IsSettingsSelected)
        {
            navigation.NavigateTo(AppPage.Settings, null);
            return;
        }

        if (args.SelectedItem is NavigationViewItem item && Enum.TryParse(item.Tag as string, out AppPage page))
            navigation.NavigateTo(page, null);
    }

    /// <summary>
    /// A page opened from within another, such as Health from Details on Home, keeps that
    /// page's item selected, so pressing the item again changes no selection. It goes back
    /// to the item's own page. Tab pages are left alone: they already show their item's tabs.
    /// </summary>
    private void OnNavigationItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked || args.InvokedItemContainer is not NavigationViewItem item || !Enum.TryParse(item.Tag as string, out AppPage page))
            return;

        AppPage? current = navigation.CurrentPage;

        if (current == null || current.Value == page || AppSections.Section(current.Value) != AppSection.None || AppSections.NavigationItem(current.Value) != page)
            return;

        navigation.NavigateTo(page, null);
    }

    private void OnNavigated(object? sender, AppPage page)
    {
        isSyncingSelection = true;
        ShellNavigationView.SelectedItem = FindItem(page);
        ShowSection(page, navigation.CurrentParameter);
        isSyncingSelection = false;
    }

    private void OnSectionTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (isSyncingSelection || sender.SelectedItem?.Tag is not string tag)
            return;

        string[] parts = tag.Split(TagSeparator);

        if (Enum.TryParse(parts[0], out AppPage page))
            navigation.NavigateTo(page, parts.Length > 1 ? parts[1] : null);
    }
    #endregion
}
