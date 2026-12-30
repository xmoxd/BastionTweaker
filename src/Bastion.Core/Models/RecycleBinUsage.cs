namespace Bastion.Core.Models;

/// <summary>
/// What the Recycle Bin holds, on every drive.
/// </summary>
public sealed class RecycleBinUsage
{
    #region Properties
    /// <summary>
    /// The total size of the items in bytes.
    /// </summary>
    public long Size { get; init; }

    /// <summary>
    /// The number of items.
    /// </summary>
    public long ItemCount { get; init; }
    #endregion
}
