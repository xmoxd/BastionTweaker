using System.Globalization;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Settings: read again each time the page opens, so exclusions added with the agent show up.
/// </summary>
public sealed partial class SettingsPage : Page
{
    #region Properties
    public SettingsViewModel ViewModel { get; }

    public UpdatesViewModel Updates { get; }
    #endregion

    public SettingsPage()
    {
        ViewModel = App.GetService<SettingsViewModel>();
        Updates = App.GetService<UpdatesViewModel>();
        InitializeComponent();
    }

    #region Override Methods
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        Updates.Load();
        await ViewModel.LoadAsync(CancellationToken.None);
        RadioButton[] options = [SystemThemeOption, LightThemeOption, DarkThemeOption];
        options[ViewModel.ThemeIndex].IsChecked = true;
    }
    #endregion

    #region Event Handlers
    /// <summary>
    /// The design spaces the three options by their own widths, which RadioButtons cannot
    /// do, so the choice is passed to the view model here.
    /// </summary>
    private void OnThemeOptionChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton option && option.Tag is string tag)
            ViewModel.ThemeIndex = int.Parse(tag, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Notification history lives under the bell in the title bar, so Open shows it there.
    /// </summary>
    private void OnOpenHistoryClick(object sender, RoutedEventArgs e)
    {
        App.GetService<ShellWindow>().OpenNotifications();
    }
    #endregion
}
