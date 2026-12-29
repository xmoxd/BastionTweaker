using Bastion.Presentation.Constants;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Clean: scan, review and clean. The view model outlives the page, so a scan keeps
/// running and its results stay while other pages are open.
/// </summary>
public sealed partial class CleanPage : Page
{
    #region Properties
    public CleanViewModel ViewModel { get; }
    #endregion

    public CleanPage()
    {
        ViewModel = App.GetService<CleanViewModel>();
        InitializeComponent();
    }

    #region Override Methods
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        string? parameter = e.Parameter as string;
        ViewModel.ViewIndex = string.Equals(parameter, NavigationParameters.LargeFiles, StringComparison.Ordinal) ? 1 : 0;

        if (string.Equals(parameter, NavigationParameters.StartScan, StringComparison.Ordinal))
            ViewModel.StartScanFromNavigation();
    }
    #endregion
}
