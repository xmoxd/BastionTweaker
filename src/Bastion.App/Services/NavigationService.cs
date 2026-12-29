using Bastion.App.Views;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Services;

/// <summary>
/// Shows pages in the shell's frame. The shell attaches its frame once it is loaded and
/// listens to <see cref="Navigated"/> to keep the navigation pane's selection in step.
/// </summary>
public sealed class NavigationService : INavigationService
{
    #region Static Fields
    private static readonly Dictionary<AppPage, Type> pageTypes = new Dictionary<AppPage, Type>
    {
        [AppPage.Home] = typeof(HomePage),
        [AppPage.Clean] = typeof(CleanPage),
        [AppPage.Startup] = typeof(StartupPage),
        [AppPage.Services] = typeof(ServicesPage),
        [AppPage.Apps] = typeof(AppsPage),
        [AppPage.Tweaks] = typeof(TweaksPage),
        [AppPage.Gaming] = typeof(GamingPage),
        [AppPage.Health] = typeof(HealthPage),
        [AppPage.Unlock] = typeof(UnlockPage),
        [AppPage.History] = typeof(HistoryPage),
        [AppPage.Vault] = typeof(VaultPage),
        [AppPage.Subscriptions] = typeof(SubscriptionsPage),
        [AppPage.Settings] = typeof(SettingsPage),
        [AppPage.BuiltInApps] = typeof(BuiltInAppsPage)
    };
    #endregion

    #region Fields
    private Frame? frame;
    #endregion

    #region Properties
    public AppPage? CurrentPage { get; private set; }

    /// <summary>
    /// The parameter the page on display was opened with, so the shell can select the
    /// matching tab.
    /// </summary>
    public object? CurrentParameter { get; private set; }
    #endregion

    #region Events
    public event EventHandler<AppPage>? Navigated;
    #endregion

    #region Public Methods
    public void Attach(Frame contentFrame)
    {
        frame = contentFrame;
        frame.Navigated += OnFrameNavigated;
    }

    public bool NavigateTo(AppPage page, object? parameter)
    {
        if (frame == null)
            return false;

        AppPage destination = AppSections.Destination(page);

        if (CurrentPage == destination && parameter == null)
            return true;

        return frame.Navigate(pageTypes[destination], parameter, new EntranceNavigationTransitionInfo());
    }
    #endregion

    #region Event Handlers
    private void OnFrameNavigated(object sender, NavigationEventArgs e)
    {
        AppPage page = pageTypes.First(pair => pair.Value == e.SourcePageType).Key;
        CurrentPage = page;
        CurrentParameter = e.Parameter;
        Navigated?.Invoke(this, page);
    }
    #endregion
}
