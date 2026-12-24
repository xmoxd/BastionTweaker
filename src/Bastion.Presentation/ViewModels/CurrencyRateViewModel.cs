using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One rate in the home currency dialog: "1 USD = [0.92] EUR". The rate is typed by the
/// user; Bastion never looks it up.
/// </summary>
public sealed partial class CurrencyRateViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial string RateText { get; set; }

    [ObservableProperty]
    public partial string HomeCurrency { get; set; } = string.Empty;
    #endregion

    #region Properties
    public string Currency { get; }

    public string Label { get; }
    #endregion

    public CurrencyRateViewModel(string currency, string label, string rateText)
    {
        Currency = currency;
        Label = label;
        RateText = rateText;
    }
}
