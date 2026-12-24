namespace Bastion.Core.Enums;

public enum ServiceChangeResult
{
    Changed,

    /// <summary>
    /// The service was already as asked.
    /// </summary>
    Unchanged,

    /// <summary>
    /// No service has that name any more.
    /// </summary>
    NotFound,

    /// <summary>
    /// A part of Windows, which Bastion does not change.
    /// </summary>
    WindowsService,

    /// <summary>
    /// A running service depends on it, so it may not be turned off or stopped.
    /// </summary>
    NeededByRunningService,

    /// <summary>
    /// Its start type is Off, so it cannot start.
    /// </summary>
    TurnedOff,

    /// <summary>
    /// Windows refused the change.
    /// </summary>
    Failed
}
