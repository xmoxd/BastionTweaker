using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One Drive card on Home: the drive's name, its size, free space and the share in use.
/// </summary>
public sealed partial class DriveCardViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TotalText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FreeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UsedText { get; set; } = string.Empty;

    /// <summary>
    /// Space in use, from 0 to 100.
    /// </summary>
    [ObservableProperty]
    public partial double UsedPercent { get; set; }
    #endregion

    #region Properties
    public string RootPath { get; init; } = string.Empty;
    #endregion
}
