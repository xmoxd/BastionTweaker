using Bastion.Core.Enums;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Whether Windows would hold notifications back right now.
/// </summary>
public interface INotificationQuietState
{
    public NotificationQuiet Read();
}
