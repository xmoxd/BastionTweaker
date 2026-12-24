namespace Bastion.Core.Enums;

public enum TweakChangeResult
{
    Changed,

    Unchanged,

    /// <summary>
    /// The tweak does not exist in the catalog, does not apply to this PC or is never offered.
    /// </summary>
    NotOffered,

    /// <summary>
    /// The tweak changes the signed-in user's settings and no signed-in user was found.
    /// </summary>
    NoDesktopUser,

    Failed
}
