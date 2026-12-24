using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Health: the PC's measures from the latest snapshot, their trends and the first snapshot
/// next to the latest. The snapshots are read again each time the page opens.
/// </summary>
public sealed partial class HealthPage : Page
{
    #region Properties
    public HealthViewModel ViewModel { get; }
    #endregion

    public HealthPage()
    {
        ViewModel = App.GetService<HealthViewModel>();
        InitializeComponent();
    }

    #region Override Methods
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync(CancellationToken.None);
    }
    #endregion
}
