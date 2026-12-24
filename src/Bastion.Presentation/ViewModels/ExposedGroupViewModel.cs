using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The findings in one scanned folder: Desktop, Documents or Downloads.
/// </summary>
public sealed partial class ExposedGroupViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public string Root { get; }

    public string Title { get; }

    public ObservableCollection<ExposedFindingViewModel> Rows { get; } = [];
    #endregion

    public ExposedGroupViewModel(string root, string title)
    {
        Root = root;
        Title = title;
    }
}
