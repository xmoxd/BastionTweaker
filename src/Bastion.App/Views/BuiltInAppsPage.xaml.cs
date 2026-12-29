using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// The Built-in Windows apps tab of Apps: the list is read again each time the page opens,
/// so apps a Windows update brought back show up.
/// </summary>
public sealed partial class BuiltInAppsPage : Page
{
    #region Properties
    public BuiltInAppsViewModel ViewModel { get; }
    #endregion

    public BuiltInAppsPage()
    {
        ViewModel = App.GetService<BuiltInAppsViewModel>();
        InitializeComponent();
    }

    #region Override Methods
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync();
    }
    #endregion
}
