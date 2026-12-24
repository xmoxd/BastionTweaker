using Bastion.Core.Models;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A card in the calendar's day panel: the subscription, what happens that day, and its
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

    public CalendarChargeViewModel(Subscription subscription, string description, string detail)
    {
        Subscription = subscription;
        Description = description;
        Detail = detail;
    }
}
