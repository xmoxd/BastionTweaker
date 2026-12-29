using Bastion.Core.Models;
using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Keeps the notification actions run, in order.
/// </summary>
public sealed class RecordingNotificationActions : INotificationActionRunner
{
    #region Properties
    public List<NotificationAction> Actions { get; } = [];
    #endregion

    #region Public Methods
    public Task RunAsync(NotificationAction action)
    {
        Actions.Add(action);
        return Task.CompletedTask;
    }
    #endregion
}
