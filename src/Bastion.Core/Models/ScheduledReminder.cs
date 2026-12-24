namespace Bastion.Core.Models;

/// <summary>
/// A notification ready to show: the only thing the sign-in task reads.
/// </summary>
public sealed record ScheduledReminder(string Id, DateOnly ShowOn, string Title, string Body);
