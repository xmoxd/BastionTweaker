namespace Bastion.Core.Enums;

/// <summary>
/// How loudly Bastion tells the person about one of its own events.
/// </summary>
public enum NotificationLevel
{
    /// <summary>
    /// Kept in Notification history only.
    /// </summary>
    Quiet,

    /// <summary>
    /// A plain Windows notification, and history.
    /// </summary>
    Simple,

    /// <summary>
    /// A card above the clock that closes after ten seconds unless the pointer is on it.
    /// </summary>
    Important,

    /// <summary>
    /// A card that stays until the person closes it or chooses an action.
    /// </summary>
    Critical
}
