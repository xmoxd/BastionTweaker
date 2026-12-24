using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A link the disk map found and did not follow.
/// </summary>
public sealed class SkippedLink
{
    #region Properties
    /// <summary>
    /// Full path of the link itself.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// What kind of link it is.
    /// </summary>
    public SkippedLinkKind Kind { get; init; }

    /// <summary>
    /// The raw reparse tag of the link.
    /// </summary>
    public uint ReparseTag { get; init; }
    #endregion
}
