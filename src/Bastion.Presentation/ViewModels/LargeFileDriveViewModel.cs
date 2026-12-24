using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One drive Large files can search, ticked when it is searched.
/// </summary>
public sealed partial class LargeFileDriveViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
    #endregion

    #region Properties
    public string Name { get; }

    public string RootPath { get; }
    #endregion

    public LargeFileDriveViewModel(string name, string rootPath, bool isSelected)
    {
        Name = name;
        RootPath = rootPath;
        IsSelected = isSelected;
    }
}
