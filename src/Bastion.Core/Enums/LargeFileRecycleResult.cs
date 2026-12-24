namespace Bastion.Core.Enums;

/// <summary>
/// How moving a large file or folder to the Recycle Bin ended.
/// </summary>
public enum LargeFileRecycleResult
{
    Moved,

    /// <summary>
    /// The drive has no Recycle Bin or the item is too big for it; nothing was deleted.
    /// </summary>
    NoRecycleBin,

    /// <summary>
    /// Your own rights do not allow it; nothing was deleted.
    /// </summary>
    NoRights,

    Failed,

    /// <summary>
    /// A game's folder, or a system, protected or installed program's folder, which Large
    /// files never moves.
    /// </summary>
    Refused
}
