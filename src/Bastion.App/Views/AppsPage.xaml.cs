using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Apps: the list is read again each time the page opens, so apps removed or installed
/// elsewhere show up.
/// </summary>
public sealed partial class AppsPage : Page
{
    #region Properties
    public AppsViewModel ViewModel { get; }
    #endregion

    public AppsPage()
    {
        ViewModel = App.GetService<AppsViewModel>();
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
