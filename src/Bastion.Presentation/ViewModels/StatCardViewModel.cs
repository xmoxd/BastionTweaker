using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One Stat card on Home: an icon and label, a value and a line of detail.
/// </summary>
public sealed partial class StatCardViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Detail { get; set; } = string.Empty;
    #endregion

    #region Properties
    /// <summary>
    /// The Segoe Fluent Icons glyph, from the design's layer name.
    /// </summary>
    public string Glyph { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;
    #endregion
}
