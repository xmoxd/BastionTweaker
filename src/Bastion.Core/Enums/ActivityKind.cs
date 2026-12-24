namespace Bastion.Core.Enums;

/// <summary>
/// What an activity record in History tells about.
/// </summary>
public enum ActivityKind
{
    /// <summary>
    /// A game session ran and everything it changed was put back.
    /// </summary>
    GameSession,

    /// <summary>
    /// A session was interrupted by a crash or restart; Bastion put back what it had changed
    /// when it next started.
    /// </summary>
    SessionRepaired,

    /// <summary>
    /// A file or folder was moved to another drive.
    /// </summary>
    FileMoved,

    /// <summary>
    /// A large file or folder was moved to the Recycle Bin.
    /// </summary>
    MovedToRecycleBin
}
