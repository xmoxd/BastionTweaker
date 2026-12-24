namespace Bastion.Core.Enums;

/// <summary>
/// The kind of link the disk map found and did not follow.
/// </summary>
public enum SkippedLinkKind
{
    /// <summary>
    /// A directory junction or a volume mount point.
    /// </summary>
    Junction,

    /// <summary>
    /// A symbolic link to a folder.
    /// </summary>
    SymbolicLink,

    /// <summary>
    /// Another reparse point that stands in for a different location.
    /// </summary>
    OtherLink
}
