using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Services;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One subscription in full: amount and cycle, the next charge, the facts, what can be done
/// with it, and its payment and price history, newest first.
/// </summary>
public sealed class SubscriptionDetailViewModel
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

    public string AmountLine { get; }

    public string NextLine { get; }

    public SubscriptionStatus Status
    {
        get
        {
            return Subscription.Status;
        }
    }

    public string StatusText { get; }

    public string PaymentMethodText { get; }

    public string CategoryText { get; }

    public string StartedText { get; }

    public string RenewsText { get; }

    public string RemindersText { get; }

    public string VaultItemText { get; }

    public string ManageText { get; }

    public bool HasManagePage
    {
        get
        {
            return Subscription.ManageUrl.Length > 0;
        }
    }

    public string NotesText { get; }

    public bool HasNotes
    {
        get
        {
            return Subscription.Notes.Length > 0;
        }
    }

    public IReadOnlyList<SubscriptionHistoryRowViewModel> Payments { get; }

    public bool HasPayments
    {
        get
        {
            return Payments.Count > 0;
        }
    }

    public IReadOnlyList<SubscriptionHistoryRowViewModel> PriceChanges { get; }

    public bool CanMarkPaid
    {
        get
        {
            return Subscription.Status == SubscriptionStatus.Active;
        }
    }

    public bool CanSkip
    {
        get
        {
            return Subscription.Status == SubscriptionStatus.Active;
        }
    }

    public bool CanCancel
    {
        get
        {
            return Subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.FreeTrial or SubscriptionStatus.Paused;
        }
    }
    #endregion

    public SubscriptionDetailViewModel(Subscription subscription, SubscriptionText text, DateOnly today, string vaultItemText, int colorIndex)
    {
        ColorIndex = colorIndex;
        DisplayFormatter formatter = text.Formatter;
        string none = formatter.GetString(StringKeys.SubscriptionsNoDate);
        Subscription = subscription;
        Glyph = SubscriptionText.GlyphOf(subscription.Category);
        Initial = SubscriptionText.Initial(subscription.Name);
        AmountLine = text.AmountPerCycle(subscription.Amount, subscription.Currency, subscription.Cycle);
        NextLine = NextLineOf(subscription, text, today);
        StatusText = text.Status(subscription.Status);
        PaymentMethodText = subscription.PaymentMethod.Length > 0 ? subscription.PaymentMethod : none;
        CategoryText = subscription.Category.Length > 0 ? subscription.Category : none;
        StartedText = subscription.StartDate == null ? none : text.Date(subscription.StartDate.Value);
        RenewsText = formatter.GetString(subscription.RenewsAutomatically ? StringKeys.SubscriptionsYes : StringKeys.SubscriptionsNo);
        RemindersText = text.Reminders(subscription.Reminders);
        VaultItemText = vaultItemText;
        ManageText = subscription.ManageUrl.Length > 0 ? ShortAddress(subscription.ManageUrl) : none;
        NotesText = subscription.Notes.Length > 0 ? subscription.Notes : none;
        Payments = [.. subscription.Payments
            .OrderByDescending(payment => payment.DueOn)
            .Select(payment => new SubscriptionHistoryRowViewModel(text.Date(payment.DueOn), formatter.GetString(payment.Kind switch
            {
                PaymentKind.Skipped => StringKeys.SubscriptionsPaymentSkipped,
                PaymentKind.Renewed => StringKeys.SubscriptionsPaymentRenewed,
                _ => StringKeys.SubscriptionsPaymentPaid
            }), payment.Kind == PaymentKind.Skipped ? none : text.Amount(payment.Amount, payment.Currency), payment.Kind == PaymentKind.Skipped))];
        PriceChanges = PriceRows(subscription, text, none);
    }

    #region Static Methods
    private static string NextLineOf(Subscription subscription, SubscriptionText text, DateOnly today)
    {
        DisplayFormatter formatter = text.Formatter;

        switch (subscription.Status)
        {
            case SubscriptionStatus.FreeTrial:
                DateOnly ends = subscription.TrialEndsOn ?? subscription.NextDue;
                return formatter.Format(StringKeys.SubscriptionsTrialEndsLine, text.Date(ends), text.InDays(ends.DayNumber - today.DayNumber));
            case SubscriptionStatus.Cancelled:
                return formatter.Format(StringKeys.SubscriptionsEndsLine, text.Date(subscription.NextDue), text.InDays(subscription.NextDue.DayNumber - today.DayNumber));
            case SubscriptionStatus.Paused:
                return subscription.PausedOn == null ? formatter.GetString(StringKeys.SubscriptionsPausedLineNoDate) : formatter.Format(StringKeys.SubscriptionsPausedLine, text.Date(subscription.PausedOn.Value));
            case SubscriptionStatus.Expired:
                return formatter.Format(StringKeys.SubscriptionsExpiredLine, text.Date(subscription.NextDue));
            default:
                return formatter.Format(StringKeys.SubscriptionsNextCharge, text.Date(subscription.NextDue), text.InDays(subscription.NextDue.DayNumber - today.DayNumber));
        }
    }

    private static List<SubscriptionHistoryRowViewModel> PriceRows(Subscription subscription, SubscriptionText text, string none)
    {
        DisplayFormatter formatter = text.Formatter;
        List<SubscriptionPriceChange> changes = [.. subscription.PriceChanges.OrderBy(change => change.ChangedOn)];
        decimal firstAmount = changes.Count > 0 ? changes[0].From : subscription.Amount;
        List<SubscriptionHistoryRowViewModel> rows = [.. changes
            .AsEnumerable()
            .Reverse()
            .Select(change => new SubscriptionHistoryRowViewModel(text.Date(change.ChangedOn), formatter.Format(StringKeys.SubscriptionsPriceChange, text.Amount(change.From, subscription.Currency), text.Amount(change.To, subscription.Currency)), string.Empty, false))];
        rows.Add(new SubscriptionHistoryRowViewModel(subscription.StartDate == null ? none : text.Date(subscription.StartDate.Value), formatter.Format(StringKeys.SubscriptionsStartedAt, text.Amount(firstAmount, subscription.Currency)), string.Empty, false));
        return rows;
    }

    /// <summary>
    /// A web address as people read it: without "https://" and the closing slash.
    /// </summary>
    public static string ShortAddress(string address)
    {
        string shown = address;

        foreach (string scheme in (string[])["https://", "http://"])
        {
            if (shown.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                shown = shown[scheme.Length..];
        }

        return shown.TrimEnd('/');
    }
    #endregion
}
