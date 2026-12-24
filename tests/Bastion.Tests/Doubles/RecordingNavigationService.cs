using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Records every navigation instead of showing pages.
/// </summary>
public sealed class RecordingNavigationService : INavigationService
{
    #region Properties
    public AppPage? CurrentPage { get; private set; }

    public List<(AppPage Page, object? Parameter)> Navigations { get; } = [];
    #endregion

    #region Public Methods
    public bool NavigateTo(AppPage page, object? parameter)
    {
        CurrentPage = page;
        Navigations.Add((page, parameter));
        return true;
    }
    #endregion
}
