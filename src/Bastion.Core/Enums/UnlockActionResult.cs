namespace Bastion.Core.Enums;

public enum UnlockActionResult
{
    Done,

    /// <summary>
    /// The app was asked to close and is still running, for example waiting for the user to
    /// save.
    /// </summary>
    StillRunning,

    Refused,

    Failed,

    /// <summary>
    /// The item can't go to the Recycle Bin on its drive; it can only be deleted permanently.
    /// </summary>
    NoRecycleBin,

    /// <summary>
    /// The signed-in user may not move the item to their Recycle Bin.
    /// </summary>
    NoRights
}
