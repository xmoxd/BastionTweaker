using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Notification history: Bastion's last notifications, newest first.
/// </summary>
public interface INotificationHistoryStore
{
    public IReadOnlyList<NotificationRecord> Load();

    public void Save(IReadOnlyList<NotificationRecord> records);
}
