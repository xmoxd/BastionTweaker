namespace Bastion.Core.Enums;

/// <summary>
/// How an automatic scan run ended.
/// </summary>
public enum AutoScanRunResult
{
    Done,

    /// <summary>
    /// The agent is not running from the installed folder, so it did nothing.
    /// </summary>
    NotInstalled,

    /// <summary>
    /// The scan for this trigger is turned off, so it did nothing.
    /// </summary>
    TurnedOff,

    /// <summary>
    /// A game session paused Bastion's scans and was still running when the wait ended.
    /// </summary>
    Paused
}
