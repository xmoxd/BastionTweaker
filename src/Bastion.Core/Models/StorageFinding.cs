using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One thing on disk that a storage detector reported: where it is, how much space it
/// takes, how careful the user must be with it and what could be done about it later.
/// Findings are read-only facts; producing one never changes the machine.
/// </summary>
public sealed record StorageFinding
{
    #region Properties
    /// <summary>
    /// The category of the detector that produced the finding.
    /// </summary>
    public required StorageCategory Category { get; init; }

    /// <summary>
    /// Full path of the folder or file the finding is about.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// Space the content occupies on disk in bytes: the clusters allocated to it, which
    /// is what removing it would free. Files hard-linked from elsewhere are counted in full.
    /// </summary>
    public long SizeOnDisk { get; init; }

    /// <summary>
    /// Sum of the file lengths in bytes. It can be larger than <see cref="SizeOnDisk"/>
    /// for compressed, sparse or cloud-only files, and smaller for many small files.
    /// </summary>
    public long LogicalSize { get; init; }

    /// <summary>
    /// How careful the user must be before acting on the finding.
    /// </summary>
    public required StorageSafety Safety { get; init; }

    /// <summary>
    /// Key of the English explanation in the app resources, one of
    /// <see cref="Constants.StorageExplanationKeys"/>.
    /// </summary>
    public required string ExplanationKey { get; init; }

    /// <summary>
    /// What a later milestone may offer to do about the finding.
    /// </summary>
    public required StorageAction Action { get; init; }

    /// <summary>
    /// When the content was last used, where the detector can tell; otherwise null.
    /// </summary>
    public DateTimeOffset? LastUsed { get; init; }

    /// <summary>
    /// Number of folders inside the finding that could not be read. When it is not
    /// zero, the sizes are a lower bound.
    /// </summary>
    public int UnreadableFolderCount { get; init; }

    /// <summary>
    /// Detector-specific details as camelCase keys with invariant-culture values,
    /// such as "version" or "currentUsage".
    /// </summary>
    public IReadOnlyDictionary<string, string> Facts { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    #endregion
}
