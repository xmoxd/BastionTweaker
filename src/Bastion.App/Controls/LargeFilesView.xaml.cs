using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

/// <summary>
/// Large files, shown inside Clean when "Large files" is chosen. Its view model outlives
/// the page, so a search keeps running and its results stay while other pages are open.
/// </summary>
public sealed partial class LargeFilesView : UserControl
{
    #region Properties
    public LargeFilesViewModel ViewModel { get; }
    #endregion

    public LargeFilesView()
    {
        ViewModel = App.GetService<LargeFilesViewModel>();
        InitializeComponent();
    }

    #region Static Methods
    public static InfoBarSeverity Severity(bool isError)
    {
        return isError ? InfoBarSeverity.Error : InfoBarSeverity.Success;
    }
    #endregion
}
