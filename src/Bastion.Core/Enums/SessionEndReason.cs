namespace Bastion.Core.Enums;

/// <summary>
/// Why a game session ended.
/// </summary>
public enum SessionEndReason
{
    GameClosed,

    InBackground,

    /// <summary>
    /// Sessions were turned off, or the program running them is closing.
    /// </summary>
    Stopped
}
