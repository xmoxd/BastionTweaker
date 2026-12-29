using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Windows' notification state as the test sets it.
/// </summary>
public sealed class FakeNotificationQuietState : INotificationQuietState
{
    #region Properties
    public NotificationQuiet Quiet { get; set; }
    #endregion

    #region Public Methods
    public NotificationQuiet Read()
    {
        return Quiet;
    }
    #endregion
}
