using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The app's saved choices. Exclusions are kept on their own, shared with the agent.
/// </summary>
public sealed record AppSettings
{
    #region Properties
    /// <summary>
    /// Folders searched for bin and obj folders; empty means the default locations.
    /// </summary>
    public IReadOnlyList<string> BuildFolders { get; init; } = [];

    public AppTheme Theme { get; init; } = AppTheme.System;

    public bool ScanAtSignIn { get; init; }

    public bool ScanWeekly { get; init; }

    /// <summary>
    /// After an automatic scan, clean the safe items with the same plan and apply path as
    /// Clean now. Off by default.
    /// </summary>
    public bool CleanSafeItemsAutomatically { get; init; }

    /// <summary>
    /// Set by the app when there are subscription or vault reminders, so the sign-in task
    /// stays to show them even with sign-in scans off. The task reads only this flag here;
    /// the reminders themselves are in the person's own profile.
    /// </summary>
    public bool RemindersAtSignIn { get; init; }

    public GameSessionSettings Gaming { get; init; } = new GameSessionSettings();

    /// <summary>
    /// Closing the window leaves Bastion running in the notification area. On by default.
    /// </summary>
    public bool KeepRunningInBackground { get; init; } = true;

    /// <summary>
    /// Locks the vault as soon as the window closes to the notification area. On by default.
    /// </summary>
    public bool LockVaultWhenHidden { get; init; } = true;

    /// <summary>
    /// Set once the person has been told that closing the window keeps Bastion running.
    /// </summary>
    public bool BackgroundNoticeShown { get; init; }

    /// <summary>
    /// Updates and problems that need a decision show as Bastion's own card above the clock;
    /// off, they use Windows notifications. On by default.
    /// </summary>
    public bool NotificationCards { get; init; } = true;

    /// <summary>
    /// Cards wait while a game or a full-screen app is in front. Windows' Do not disturb is
    /// respected whatever this says. On by default.
    /// </summary>
    public bool QuietDuringFullScreen { get; init; } = true;

    /// <summary>
    /// Looks for a new release on GitHub once a day. Bastion asks before it downloads or
    /// installs anything. On by default.
    /// </summary>
    public bool CheckForUpdatesAutomatically { get; init; } = true;

    /// <summary>
    /// When GitHub last answered the update check; the default value means never.
    /// </summary>
    public DateTimeOffset LastUpdateCheck { get; init; }
    #endregion
}
