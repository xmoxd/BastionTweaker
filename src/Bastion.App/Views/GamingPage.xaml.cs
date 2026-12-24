using System.ComponentModel;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Gaming: the game session and, on its second tab, what Bastion reads about the graphics
/// card and displays. The session running now is read again each time the page opens.
/// </summary>
public sealed partial class GamingPage : Page
{
    #region Properties
    public GamingViewModel ViewModel { get; }
    #endregion

    public GamingPage()
    {
        ViewModel = App.GetService<GamingViewModel>();
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    #region Override Methods
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.ShowSession();

        if (ViewModel.IsGraphicsView)
            await Graphics.ViewModel.LoadAsync();
    }
    #endregion

    #region Event Handlers
    /// <summary>
    /// The graphics card and displays are read each time the Graphics tab is chosen.
    /// </summary>
    private async void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GamingViewModel.IsGraphicsView) && ViewModel.IsGraphicsView)
            await Graphics.ViewModel.LoadAsync();
    }
    #endregion
}
