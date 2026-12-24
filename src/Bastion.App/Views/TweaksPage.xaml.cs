using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Tweaks: every tweak's state is read again and compared with the machine each time the
/// page opens, so a tweak Windows reset shows up in the banner.
/// </summary>
public sealed partial class TweaksPage : Page
{
    #region Properties
    public TweaksViewModel ViewModel { get; }
    #endregion

    public TweaksPage()
    {
        ViewModel = App.GetService<TweaksViewModel>();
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
