namespace Bastion.Core.Enums;

/// <summary>
/// Bastion's scheduled tasks: the scan at sign-in, the weekly scan, and the game session
/// watcher Automatic mode starts at sign-in.
/// </summary>
public enum AutoScanTrigger
{
    SignIn,
    Weekly,

    /// <summary>
    /// Not a scan: the sign-in task that starts game sessions in Automatic mode.
    /// </summary>
    GameWatch
}
