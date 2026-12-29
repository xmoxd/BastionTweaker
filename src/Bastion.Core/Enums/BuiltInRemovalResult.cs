namespace Bastion.Core.Enums;

public enum BuiltInRemovalResult
{
    /// <summary>
    /// Gone for every account and no longer provisioned for new ones.
    /// </summary>
    Removed,

    /// <summary>
    /// Windows reported no error, but the package is still there afterwards.
    /// </summary>
    StillPresent,

    /// <summary>
    /// Windows refused or the app is not one Bastion removes.
    /// </summary>
    Failed
}
