using Bastion.Presentation.Enums;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A period card: what was paid in it and how many payments that was. Selecting the card
/// shows its payments below.
/// </summary>
public sealed partial class PaymentPeriodViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial string TotalText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
    #endregion

    #region Properties
    public PaymentPeriod Period { get; }

    public string Title { get; }

    public string Glyph { get; }

    public int ColorIndex { get; }
    #endregion

    public PaymentPeriodViewModel(PaymentPeriod period, string title, string glyph, int colorIndex)
    {
        Period = period;
        Title = title;
        Glyph = glyph;
        ColorIndex = colorIndex;
    }
}
