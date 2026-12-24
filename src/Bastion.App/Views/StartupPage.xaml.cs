using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Startup: every entry is read again each time the page opens, so changes made in Task
/// Manager or by an installer show up.
/// </summary>
public sealed partial class StartupPage : Page
{
    #region Properties
    public StartupViewModel ViewModel { get; }
    #endregion

    public StartupPage()
    {
        ViewModel = App.GetService<StartupViewModel>();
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
