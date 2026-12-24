using Bastion.Core.Enums;

namespace Bastion.Core.Services;

/// <summary>
/// What git's answer about a bin or obj folder allows.
/// </summary>
public static class BuildOutputRules
{
    #region Static Methods
    /// <summary>
    /// True when git's answer lets the folder be deleted: nothing in it is tracked, it is in
    /// no repository, or git is not installed so no repository can depend on it. A tracked
    /// file, a failed check or a check that timed out keeps it.
    /// </summary>
    public static bool IsUntracked(GitTracking state)
    {
        return state == GitTracking.Untracked || state == GitTracking.NotInRepository || state == GitTracking.GitNotInstalled;
    }
    #endregion
}
