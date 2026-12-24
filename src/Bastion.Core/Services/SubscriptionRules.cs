using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// What a subscription may hold. Everything read from a file or a CSV passes through
/// <see cref="Problems"/> before Bastion uses it, so a changed or hostile file cannot
/// smuggle in huge text, impossible dates or a card number.
/// </summary>
public static class SubscriptionRules
{
    #region Constants
    public const int MaximumNameLength = 200;
    public const int MaximumLabelLength = 100;
    public const int MaximumUrlLength = 2048;
    public const int MaximumNotesLength = 10_000;
    public const int MaximumSubscriptions = 5_000;
    public const int MaximumHistory = 2_000;
    public const decimal MaximumAmount = 1_000_000_000m;
    #endregion

    #region Static Fields
    private static readonly int[] allowedReminders = [7, 3, 1, 0];
    private static readonly DateOnly earliest = new DateOnly(1990, 1, 1);
    private static readonly DateOnly latest = new DateOnly(2200, 12, 31);
    #endregion

    #region Static Methods
    /// <summary>
    /// Plain-language reasons the subscription cannot be saved; empty when it can.
    /// </summary>
    public static List<string> Problems(Subscription subscription)
    {
        List<string> problems = [];

        if (string.IsNullOrWhiteSpace(subscription.Name))
            problems.Add("Give it a name.");

        if (subscription.Name.Length > MaximumNameLength)
            problems.Add($"The name is longer than {MaximumNameLength} characters.");

        if (subscription.Amount < 0 || subscription.Amount > MaximumAmount)
            problems.Add("The amount must be zero or more.");

        if (!IsCurrencyCode(subscription.Currency))
            problems.Add("The currency must be a three-letter code such as EUR or USD.");

        if (!Enum.IsDefined(subscription.Cycle.Unit) || subscription.Cycle.Every < 1 || subscription.Cycle.Every > BillingCycle.MaximumEvery(subscription.Cycle.Unit))
            problems.Add("The billing cycle is not one Bastion understands.");

        if (!Enum.IsDefined(subscription.Status))
            problems.Add("The status is not one Bastion understands.");

        if (subscription.AnchorDay is < 1 or > 31)
            problems.Add("The day of the month must be between 1 and 31.");

        if (!IsSaneDate(subscription.NextDue) || !IsSaneDate(subscription.StartDate) || !IsSaneDate(subscription.TrialEndsOn) || !IsSaneDate(subscription.CancelledOn) || !IsSaneDate(subscription.PausedOn))
            problems.Add("A date is outside the years Bastion accepts.");

        if (subscription.Status == SubscriptionStatus.FreeTrial && subscription.TrialEndsOn == null)
            problems.Add("A free trial needs the day it ends.");

        if (subscription.Category.Length > MaximumLabelLength || subscription.PaymentMethod.Length > MaximumLabelLength)
            problems.Add($"Labels are at most {MaximumLabelLength} characters.");

        if (CardNumberGuard.LooksLikeCardNumber(subscription.PaymentMethod) || CardNumberGuard.LooksLikeCardNumber(subscription.Notes) || CardNumberGuard.LooksLikeCardNumber(subscription.Name))
            problems.Add("That looks like a whole card number. Bastion keeps a label only, such as \"Visa ending 4242\", so a card number never sits in a file on this PC.");

        if (subscription.ManageUrl.Length > 0 && !IsWebAddress(subscription.ManageUrl))
            problems.Add("The manage link must start with https:// or http://.");

        if (subscription.Notes.Length > MaximumNotesLength)
            problems.Add($"Notes are at most {MaximumNotesLength} characters.");

        if (subscription.Reminders.Count > allowedReminders.Length || subscription.Reminders.Any(days => !allowedReminders.Contains(days)) || subscription.Reminders.Distinct().Count() != subscription.Reminders.Count)
            problems.Add("Reminders can be 7, 3 or 1 days before, or on the day.");

        if (subscription.Payments.Count > MaximumHistory || subscription.PriceChanges.Count > MaximumHistory)
            problems.Add("The history is longer than Bastion keeps.");

        if (subscription.Payments.Any(payment => !IsSaneDate(payment.DueOn) || !IsSaneDate(payment.RecordedOn) || payment.Amount < 0 || payment.Amount > MaximumAmount || !IsCurrencyCode(payment.Currency) || !Enum.IsDefined(payment.Kind)))
            problems.Add("A payment in the history is not valid.");

        if (subscription.PriceChanges.Any(change => !IsSaneDate(change.ChangedOn) || change.From < 0 || change.To < 0 || change.From > MaximumAmount || change.To > MaximumAmount))
            problems.Add("A price change in the history is not valid.");

        return problems;
    }

    public static bool IsCurrencyCode(string? code)
    {
        return code != null && code.Length == 3 && code.All(char.IsAsciiLetterUpper);
    }

    public static bool IsWebAddress(string text)
    {
        return text.Length <= MaximumUrlLength && Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
    }

    private static bool IsSaneDate(DateOnly? date)
    {
        return date == null || (date >= earliest && date <= latest);
    }
    #endregion
}
