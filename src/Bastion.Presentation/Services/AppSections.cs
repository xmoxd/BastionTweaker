using Bastion.Presentation.Enums;

namespace Bastion.Presentation.Services;

/// <summary>
/// The app's structure: six main navigation items, with pages that belong together shown
/// as tabs of one item. Clean has Clean up, Large files and Locked files; Apps has
/// Installed apps, Built-in Windows apps and Startup; Optimize has Tweaks, Services and Gaming. Health trends are
/// on Home, so a link to Health opens Home. Figma: Navigation pane (redesign).
/// </summary>
public static class AppSections
{
    #region Static Methods
    /// <summary>
    /// The page a link to <paramref name="page"/> opens: Health is part of Home now.
    /// </summary>
    public static AppPage Destination(AppPage page)
    {
        return page == AppPage.Health ? AppPage.Home : page;
    }

    /// <summary>
    /// The page named by the navigation item that is selected while <paramref name="page"/>
    /// is shown. Optimize's item names Tweaks, its first tab.
    /// </summary>
    public static AppPage NavigationItem(AppPage page)
    {
        return page switch
        {
            AppPage.Unlock => AppPage.Clean,
            AppPage.Startup or AppPage.BuiltInApps => AppPage.Apps,
            AppPage.Services or AppPage.Gaming => AppPage.Tweaks,
            AppPage.Health => AppPage.Home,
            _ => page
        };
    }

    /// <summary>
    /// The tabs <paramref name="page"/> is one of, or None for a page on its own.
    /// </summary>
    public static AppSection Section(AppPage page)
    {
        return page switch
        {
            AppPage.Clean or AppPage.Unlock => AppSection.Clean,
            AppPage.Apps or AppPage.BuiltInApps or AppPage.Startup => AppSection.Apps,
            AppPage.Tweaks or AppPage.Services or AppPage.Gaming => AppSection.Optimize,
            _ => AppSection.None
        };
    }
    #endregion
}
