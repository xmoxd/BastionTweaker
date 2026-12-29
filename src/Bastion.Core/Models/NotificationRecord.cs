using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One of Bastion's own notifications as Notification history keeps it. The texts are
/// written when it is made, in the language Bastion used then.
/// </summary>
public sealed record NotificationRecord
{
    #region Properties
    public Guid Id { get; init; } = Guid.NewGuid();

    public NotificationTopic Topic { get; init; }

    public NotificationLevel Level { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Body { get; init; } = string.Empty;

    /// <summary>
    /// The longer explanation behind Show details; empty when there is none.
    /// </summary>
    public string Details { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    public bool IsRead { get; init; }

    /// <summary>
    /// The buttons, the first being the main one. History shows the first as a link.
    /// </summary>
    public IReadOnlyList<NotificationAction> Actions { get; init; } = [];

    /// <summary>
    /// Tells one source's notifications apart, as the time of the automatic scan does, so
    /// the same event is not added twice. Empty when it does not matter.
    /// </summary>
    public string SourceKey { get; init; } = string.Empty;
    #endregion
}
