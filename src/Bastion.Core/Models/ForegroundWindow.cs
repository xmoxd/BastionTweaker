namespace Bastion.Core.Models;

/// <summary>
/// The window in front, as the foreground watcher reports it.
/// </summary>
public sealed class ForegroundWindow
{
    #region Properties
    public required nint Handle { get; init; }

    public required int ProcessId { get; init; }

    /// <summary>
    /// True when the window covers its whole monitor: full screen or borderless.
    /// </summary>
    public required bool CoversMonitor { get; init; }
    #endregion
}
