using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

/// <summary>
/// Keeps an InfoBar's colours in step with the theme. An InfoBar takes its background and
/// icon colours from its severity's visual state, which keeps the brushes of the theme it
/// was first drawn in; on a cached page, changing the theme in Settings left Vault's
/// warnings light in Dark and dark in Light. When the theme changes, the severity state is
/// applied again so the brushes are looked up in the new theme. Every InfoBar gets this
/// through the implicit style in App.xaml.
/// </summary>
public static class InfoBarTheme
{
    #region Static Fields
    public static readonly DependencyProperty FollowsThemeProperty = DependencyProperty.RegisterAttached("FollowsTheme", typeof(bool), typeof(InfoBarTheme), new PropertyMetadata(false, OnFollowsThemeChanged));
    #endregion

    #region Static Methods
    public static bool GetFollowsTheme(InfoBar infoBar)
    {
        return (bool)infoBar.GetValue(FollowsThemeProperty);
    }

    public static void SetFollowsTheme(InfoBar infoBar, bool value)
    {
        infoBar.SetValue(FollowsThemeProperty, value);
    }

    private static void OnFollowsThemeChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not InfoBar infoBar)
            return;

        infoBar.ActualThemeChanged -= OnActualThemeChanged;
        infoBar.Loaded -= OnLoaded;
        if (!(bool)e.NewValue)
            return;

        infoBar.ActualThemeChanged += OnActualThemeChanged;
        infoBar.Loaded += OnLoaded;
    }

    private static void Refresh(InfoBar infoBar)
    {
        InfoBarSeverity severity = infoBar.Severity;
        infoBar.Severity = severity == InfoBarSeverity.Informational ? InfoBarSeverity.Warning : InfoBarSeverity.Informational;
        infoBar.Severity = severity;
    }

    private static void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        Refresh((InfoBar)sender);
    }

    /// <summary>
    /// A page kept in the cache is out of the window while the theme changes and hears no
    /// change, so its InfoBars are refreshed each time they are shown again.
    /// </summary>
    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        Refresh((InfoBar)sender);
    }
    #endregion
}
