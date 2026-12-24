using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

/// <summary>
/// The body of the "Choose programs to hold back" dialog; Done keeps the lists, Cancel
/// leaves them as they were.
/// </summary>
public sealed partial class ProgramListsContent : UserControl
{
    #region Properties
    public ProgramListsViewModel ViewModel { get; }
    #endregion

    public ProgramListsContent(ProgramListsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }
}
