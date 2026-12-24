using Bastion.Core.Models;

namespace Bastion.Windows.Storage;

/// <summary>
/// The outcome of measuring one folder: missing, unreadable, or measured with totals.
/// </summary>
public sealed class FolderMeasurement
{
    #region Properties
    public required string Path { get; init; }

    /// <summary>
    /// False when the folder does not exist or is a link, which detectors skip.
    /// </summary>
    public bool Exists { get; init; }

    /// <summary>
    /// False when the folder exists but its own listing could not be read.
    /// </summary>
    public bool IsReadable { get; init; }

    /// <summary>
    /// Totals of the folder, or null when it was not measured.
    /// </summary>
    public DiskMapNode? Node { get; init; }

    /// <summary>
    /// Folders inside that could not be read.
    /// </summary>
    public int UnreadableFolderCount { get; init; }
    #endregion
}
