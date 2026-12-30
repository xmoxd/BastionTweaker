namespace Bastion.Core.Models;

/// <summary>
/// One row read for the import preview, by its line in the text. An empty amount reads as
/// zero with <see cref="NeedsAmount"/>, and an empty next due date with
/// <see cref="NeedsNextDue"/>, so the person can fill them in before the row is added.
/// <see cref="Problem"/> names a mistake that filling in cannot fix, such as a currency
/// that is not a three-letter code; such a row is never added.
/// </summary>
public sealed record SubscriptionDraft(int Line, Subscription Subscription, bool NeedsAmount, bool NeedsNextDue, string? Problem);
