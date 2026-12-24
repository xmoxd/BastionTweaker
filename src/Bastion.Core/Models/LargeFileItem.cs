namespace Bastion.Core.Models;

/// <summary>
/// One big file or folder Large files lists.
/// </summary>
public sealed class LargeFileItem
{
    #region Properties
    public required string Path { get; init; }

    public bool IsFolder { get; init; }

    public long SizeOnDisk { get; init; }

    public long LogicalSize { get; init; }

    /// <summary>
    /// For a folder, how many files it holds.
    /// </summary>
    public long FileCount { get; init; }

    /// <summary>
    /// When anything in it was last created or written. Last-access times are never used.
    /// </summary>
    public DateTimeOffset? LastChanged { get; init; }

    /// <summary>
    /// For a game's folder, the game's name and its launcher; such a folder is never moved
    /// by Bastion.
    /// </summary>
    public string? GameName { get; init; }

    public string? GameSource { get; init; }
    #endregion
}
