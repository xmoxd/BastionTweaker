namespace Bastion.Core.Enums;

/// <summary>
/// What git says about the files inside a folder.
/// </summary>
public enum GitTracking
{
    /// <summary>
    /// The folder is in a repository and git tracks none of its files.
    /// </summary>
    Untracked,

    /// <summary>
    /// Git tracks at least one file inside the folder.
    /// </summary>
    Tracked,

    /// <summary>
    /// The folder is not inside a git repository.
    /// </summary>
    NotInRepository,

    /// <summary>
    /// Git is not installed, or not on PATH.
    /// </summary>
    GitNotInstalled,

    /// <summary>
    /// Git could not answer, or was not asked because Bastion runs elevated. The answer is
    /// unknown, so the folder is treated as if it might be tracked.
    /// </summary>
    Failed,

    /// <summary>
    /// Git did not answer in time and was stopped. The answer is unknown, so the folder is
    /// treated as if it might be tracked.
    /// </summary>
    TimedOut
}
