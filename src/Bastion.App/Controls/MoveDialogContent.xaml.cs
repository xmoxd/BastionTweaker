using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

/// <summary>
/// The body of the "Move to another drive" dialog; the dialog's own buttons drive it.
/// </summary>
public sealed partial class MoveDialogContent : UserControl
{
    #region Properties
    public MoveDialogViewModel ViewModel { get; }
    #endregion

    public MoveDialogContent(MoveDialogViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }
}
