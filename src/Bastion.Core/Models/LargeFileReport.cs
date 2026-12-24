namespace Bastion.Core.Models;

/// <summary>
/// What one Large files search found.
/// </summary>
public sealed class LargeFileReport
{
    #region Properties
    public required IReadOnlyList<LargeFileItem> Items { get; init; }

    public required IReadOnlyList<string> DriveRoots { get; init; }

    public long MinimumSize { get; init; }

    public DateTimeOffset ScannedAt { get; init; }

    /// <summary>
    /// Folders your own rights did not let the search read.
    /// </summary>
    public int UnreadableFolderCount { get; init; }
    #endregion
}
