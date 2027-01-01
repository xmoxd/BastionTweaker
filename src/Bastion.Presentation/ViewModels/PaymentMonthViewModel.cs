using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One bar of "Paid each month". <see cref="Share"/> is its height as a share of the
/// largest month.
/// </summary>
public sealed partial class PaymentMonthViewModel : ObservableObject
{
    #region Constants
    private const double FullHeight = 84;
    private const double SmallestHeight = 3;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
    #endregion

    #region Properties
    public DateOnly Month { get; }

    public string Label { get; }

    public string ValueText { get; }

    /// <summary>
    /// The month and its amount in full, for the tooltip and screen readers.
    /// </summary>
    public string FullText { get; }

    public double Share { get; }

    public double BarHeight
    {
        get
        {
            return Math.Max(SmallestHeight, Share * FullHeight);
        }
    }
    #endregion

    public PaymentMonthViewModel(DateOnly month, string label, string valueText, string fullText, double share)
    {
        Month = month;
        Label = label;
        ValueText = valueText;
        FullText = fullText;
        Share = Math.Clamp(share, 0, 1);
    }
}
