using Bastion.Presentation.Enums;

namespace Bastion.Presentation.Interfaces;

/// <summary>
/// Moves the main window between its pages, so view models can send the user somewhere
/// without knowing about frames or page types.
/// </summary>
public interface INavigationService
{
    /// <summary>
    /// The page on display, or null before the first navigation.
    /// </summary>
    public AppPage? CurrentPage { get; }

    /// <summary>
    /// Shows the page. The parameter reaches the page as its navigation parameter.
    /// Returns false when the page could not be shown.
    /// </summary>
    public bool NavigateTo(AppPage page, object? parameter);
}
