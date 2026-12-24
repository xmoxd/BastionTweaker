using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A reminder to show on <see cref="ShowOn"/>. For a subscription it names the
/// subscription, the amount and the date of the charge or trial end; for the vault it
/// carries only how many items expire by <see cref="DueOn"/>, never their names.
/// </summary>
public sealed record PlannedReminder(string Id, DateOnly ShowOn, ReminderKind Kind, DateOnly DueOn, int DaysBefore, string SubscriptionName, decimal Amount, string Currency, int Count, string PaymentMethod = "");
