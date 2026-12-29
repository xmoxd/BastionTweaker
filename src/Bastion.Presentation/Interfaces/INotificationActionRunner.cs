using Bastion.Core.Models;

namespace Bastion.Presentation.Interfaces;

/// <summary>
/// Does what a notification's button says: opens a page, or starts or checks for an
/// update. The app implements it, as only the app has the window and the updater.
/// </summary>
public interface INotificationActionRunner
{
    public Task RunAsync(NotificationAction action);
}
