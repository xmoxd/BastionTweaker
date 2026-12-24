using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Bastion.App.Views;

/// <summary>
/// Unlock: a typed path is checked when Enter is pressed; Browse file and Browse folder
/// check the chosen one at once.
/// </summary>
public sealed partial class UnlockPage : Page
{
    #region Properties
    public UnlockViewModel ViewModel { get; }
    #endregion

    public UnlockPage()
    {
        ViewModel = App.GetService<UnlockViewModel>();
        InitializeComponent();
    }

    #region Event Handlers
    private void OnPathKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;

        e.Handled = true;

        if (sender is TextBox box)
            ViewModel.PathText = box.Text;

        ViewModel.CheckCommand.Execute(null);
    }
    #endregion
}
