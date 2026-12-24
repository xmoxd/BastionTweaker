namespace Bastion.Core.Enums;

/// <summary>
/// How far the search for what holds a path got.
/// </summary>
public enum HolderSearchStatus
{
    /// <summary>
    /// Every holder was looked for.
    /// </summary>
    Complete,

    /// <summary>
    /// The search ran out of time or got stuck; the holders found before that are listed.
    /// </summary>
    Incomplete,

    /// <summary>
    /// The search could not run at all.
    /// </summary>
    Failed
}
