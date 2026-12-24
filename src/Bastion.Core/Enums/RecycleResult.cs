namespace Bastion.Core.Enums;

/// <summary>
/// How moving an item to the signed-in user's Recycle Bin went.
/// </summary>
public enum RecycleResult
{
    Moved,

    /// <summary>
    /// The drive has no Recycle Bin, or the item is too large for it; nothing was deleted.
    /// </summary>
    NoRecycleBin,

    /// <summary>
    /// The signed-in user may not move the item; nothing was deleted.
    /// </summary>
    NoRights,

    Failed
}
