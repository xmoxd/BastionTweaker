using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One button of a notification.
/// </summary>
public sealed record NotificationAction
{
    #region Properties
    public string Text { get; init; } = string.Empty;

    public NotificationCommand Command { get; init; }

    /// <summary>
    /// The page for <see cref="NotificationCommand.OpenPage"/>; empty otherwise.
    /// </summary>
    public string Argument { get; init; } = string.Empty;
    #endregion
}
