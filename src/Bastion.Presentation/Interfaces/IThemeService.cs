using Bastion.Core.Enums;

namespace Bastion.Presentation.Interfaces;

/// <summary>
/// Applies the app's theme to the window and its title bar.
/// </summary>
public interface IThemeService
{
    public void Apply(AppTheme theme);
}
