using System.Collections.Specialized;
using Bastion.App.Services;
using Bastion.Core.Enums;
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
    #endregion

    #region Fields
    private readonly NavigationService navigation;
    private readonly OptionalFeatureRunner features;
    private readonly LaunchRequest launch;
    private bool isSyncingSelection;
    #endregion

    #region Properties
    public ShellViewModel ViewModel { get; }

    public StartupNoticesViewModel Notices { get; }
    #endregion

    public ShellWindow(ShellViewModel viewModel, StartupNoticesViewModel notices, NavigationService navigation, OptionalFeatureRunner features, LaunchRequest launch)
    {
        ViewModel = viewModel;
        Notices = notices;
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

        string tag = page.ToString();
        return ShellNavigationView.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(item => string.Equals(item.Tag as string, tag, StringComparison.Ordinal));
    }
    #endregion

    #region Event Handlers
    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnRootLoaded;
        SizeToDesign();
        navigation.NavigateTo(launch.Page ?? AppPage.Home, null);
        Notices.Start();
        _ = CheckTweaksAsync();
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

    private void OnNavigated(object? sender, AppPage page)
    {
        isSyncingSelection = true;
        ShellNavigationView.SelectedItem = FindItem(page);
        isSyncingSelection = false;
    }
    #endregion
}
