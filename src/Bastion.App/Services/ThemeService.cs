using Bastion.App.Views;
using Bastion.Core.Enums;
using Bastion.Presentation.Interfaces;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Bastion.App.Services;

/// <summary>
/// Sets the theme on the window's content and its title bar buttons. "Use system
/// setting" follows Windows and changes with it.
/// </summary>
public sealed class ThemeService : IThemeService
{
    #region Fields
    private readonly ShellWindow shellWindow;
    #endregion

    public ThemeService(ShellWindow shellWindow)
    {
        this.shellWindow = shellWindow;
    }

    #region Public Methods
    public void Apply(AppTheme theme)
    {
        if (shellWindow.Content is FrameworkElement root)
            root.RequestedTheme = ToElementTheme(theme);

        shellWindow.AppWindow.TitleBar.PreferredTheme = ToTitleBarTheme(theme);
    }
    #endregion

    #region Static Methods
    private static ElementTheme ToElementTheme(AppTheme theme)
    {
        switch (theme)
        {
            case AppTheme.Light:
                return ElementTheme.Light;
            case AppTheme.Dark:
                return ElementTheme.Dark;
            default:
                return ElementTheme.Default;
        }
    }

    private static TitleBarTheme ToTitleBarTheme(AppTheme theme)
    {
        switch (theme)
        {
            case AppTheme.Light:
                return TitleBarTheme.Light;
            case AppTheme.Dark:
                return TitleBarTheme.Dark;
            default:
                return TitleBarTheme.UseDefaultAppMode;
        }
    }
    #endregion
}
