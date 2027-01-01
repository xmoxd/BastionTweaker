using Bastion.Core.Models;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A card in the calendar's day panel: the subscription in its colour, what happens that day, its
/// payment method and whether it renews on its own.
/// </summary>
public sealed class CalendarChargeViewModel
{
    #region Properties
    public Subscription Subscription { get; }

    public string Name
    {
        get
        {
            return Subscription.Name;
        }
    }

    public string Initial { get; }

    public int ColorIndex { get; }

    public string AmountText { get; }

    public string Description { get; }

    public string Detail { get; }

    public bool HasManagePage
    {
        get
        {
            return Subscription.ManageUrl.Length > 0;
        }
    }
    #endregion

    public CalendarChargeViewModel(Subscription subscription, string initial, int colorIndex, string amountText, string description, string detail)
    {
        Subscription = subscription;
        Initial = initial;
        ColorIndex = colorIndex;
        AmountText = amountText;
        Description = description;
        Detail = detail;
    }
}
