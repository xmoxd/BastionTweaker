namespace Bastion.Core.Enums;

/// <summary>
/// Why a clean left a file, folder or link in place.
/// </summary>
public enum CleanSkipReason
{
    /// <summary>
    /// The plan item is not something a clean may delete: its root is not the current
    /// user's temporary folder, the NuGet HTTP cache or a project folder under a build
    /// root, or it is not directly inside that root.
    /// </summary>
    NotAllowed,

    /// <summary>
    /// Opened by handle, the item resolved outside its allowed root, for example because
    /// a folder on the way was replaced by a junction.
    /// </summary>
    OutsideAllowedRoot,

    /// <summary>
    /// The entry is, or is inside, a protected folder: Windows\Installer,
    /// ProgramData\Package Cache or the component store. These are never deleted.
    /// </summary>
    Protected,

    /// <summary>
    /// The entry is, or is inside, an excluded path: given with --exclude, kept in the
    /// exclusion list, or the repository the agent runs from.
    /// </summary>
    Excluded,

    /// <summary>
    /// The item no longer exists.
    /// </summary>
    Missing,

    /// <summary>
    /// Another program has the file open.
    /// </summary>
    InUse,

    /// <summary>
    /// Windows refused access.
    /// </summary>
    AccessDenied,

    /// <summary>
    /// A temporary file or link created or written in the last 24 hours.
    /// </summary>
    TooRecent,

    /// <summary>
    /// A bin or obj folder with no project file beside it any more.
    /// </summary>
    NoProjectFile,

    /// <summary>
    /// A bin or obj folder no longer proven to be build output: its obj folder, or the obj
    /// folder beside it, holds no project.assets.json or *.nuget.g.props file, neither at its
    /// top level nor in a folder directly inside it.
    /// </summary>
    NoBuildEvidence,

    /// <summary>
    /// A reparse point that is not a link, such as a cloud placeholder; it is not deleted.
    /// </summary>
    SpecialFile,

    /// <summary>
    /// The entry changed while it was being deleted, for example a file became a folder.
    /// </summary>
    Changed,

    /// <summary>
    /// Deleting failed for another reason, given in the detail.
    /// </summary>
    Failed,

    /// <summary>
    /// A temporary file another program had open. Windows deletes it at the next restart;
    /// Bastion asks for that only when it runs elevated.
    /// </summary>
    RemovedAtRestart
}
