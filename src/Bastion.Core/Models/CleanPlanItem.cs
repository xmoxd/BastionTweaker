using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One file or folder a clean plan would delete, and the root it must stay inside.
/// </summary>
public sealed class CleanPlanItem
{
    #region Properties
    public required CleanItemKind Kind { get; init; }

    /// <summary>
    /// The storage category the item came from.
    /// </summary>
    public required StorageCategory Category { get; init; }

    /// <summary>
    /// Full path of the file or folder, as the scan found it.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// The folder the item must stay inside: the project folder for build output, the
    /// cache folder or the temporary folder otherwise.
    /// </summary>
    public required string AllowedRoot { get; init; }

    /// <summary>
    /// The allowed root as Windows resolved it when the plan was made. Deleting refuses
    /// the item when the root resolves anywhere else, for example after it was replaced
    /// by a junction.
    /// </summary>
    public required string ResolvedAllowedRoot { get; init; }

    public bool IsFolder { get; init; }

    /// <summary>
    /// True when the item is a junction or symbolic link; only the link itself is removed.
    /// </summary>
    public bool IsLink { get; init; }

    /// <summary>
    /// Size on disk of what would be deleted, in bytes.
    /// </summary>
    public long SizeOnDisk { get; init; }

    /// <summary>
    /// Number of files that would be deleted.
    /// </summary>
    public long FileCount { get; init; }

    /// <summary>
    /// For a review item, true when Full mode cleans it: a package version no project uses
    /// whose files are all older than 90 days. Always false for safe items.
    /// </summary>
    public bool IsSuggested { get; init; }

    /// <summary>
    /// For a package version, true when a project.assets.json under the build folders refers
    /// to it.
    /// </summary>
    public bool IsUsed { get; init; }

    /// <summary>
    /// When the newest file in the item was created or written, where the plan measured it.
    /// </summary>
    public DateTimeOffset? LastChanged { get; init; }
    #endregion
}
