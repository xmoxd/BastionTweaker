using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Services;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One row of the subscriptions list: icon or initial, name and payment label, amount and
/// cycle, next due date with how far away it is, and a status pill for anything not active.
/// </summary>
public sealed class SubscriptionRowViewModel
{
    #region Properties
    public Subscription Subscription { get; }

    public Guid Id
    {
        get
        {
            return Subscription.Id;
        }
    }

    public string Name
    {
        get
        {
            return Subscription.Name;
        }
    }

    public string PaymentText
    {
        get
        {
            return Subscription.PaymentMethod;
        }
    }

    public bool HasPayment
    {
        get
        {
            return Subscription.PaymentMethod.Length > 0;
        }
    }

    public string Glyph { get; }

    public bool HasGlyph
    {
        get
        {
            return Glyph.Length > 0;
        }
    }

    public string Initial { get; }

    public int ColorIndex { get; }

    public string AmountText { get; }

    public string CycleText { get; }

    public string DateText { get; }

    public string DueText { get; }

    public SubscriptionStatus Status
    {
        get
        {
            return Subscription.Status;
        }
    }

    public string StatusText { get; }

    public bool ShowStatus
    {
        get
        {
            return Subscription.Status != SubscriptionStatus.Active;
        }
    }

    public bool IsTrial
    {
        get
        {
            return Subscription.Status == SubscriptionStatus.FreeTrial;
        }
    }

    public bool IsDueSoon { get; }
    #endregion

    public SubscriptionRowViewModel(Subscription subscription, SubscriptionText text, DateOnly today, int colorIndex)
    {
        ColorIndex = colorIndex;
        Subscription = subscription;
        Glyph = SubscriptionText.GlyphOf(subscription.Category);
        Initial = SubscriptionText.Initial(subscription.Name);
        AmountText = text.Amount(subscription.Amount, subscription.Currency);
        CycleText = text.CycleLabel(subscription.Cycle);
        DateText = text.DueDate(subscription);
        DueText = text.DueLabel(subscription, today);
        StatusText = text.Status(subscription.Status);
        int days = subscription.NextDue.DayNumber - today.DayNumber;
        IsDueSoon = subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.FreeTrial && days is >= 0 and <= 7;
    }
}
