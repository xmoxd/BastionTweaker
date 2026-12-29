using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;

namespace Bastion.Presentation.Services;

/// <summary>
/// The app's own events as notifications. Each is made here, in one place, so history
/// shows them the same way whoever posts them.
/// </summary>
public static class NotificationSources
{
    #region Constants
    private const string CleanPage = "clean";
    private const string SettingsPage = "settings";
    private const string ScanKeyPrefix = "scan:";
    #endregion

    #region Static Fields
    /// <summary>
    /// An automatic scan older than this is not added: it was seen long ago, or Bastion was
    /// not used for a while and the result no longer says much.
    /// </summary>
    private static readonly TimeSpan scanAge = TimeSpan.FromDays(7);
    #endregion

    #region Static Methods
    /// <summary>
    /// The vault locked because the window closed to the notification area. History only.
    /// </summary>
    public static NotificationRecord VaultLockedWhenHidden(ILocalizedStrings strings)
    {
        return new NotificationRecord { Topic = NotificationTopic.Vault, Level = NotificationLevel.Quiet, Title = strings.GetString(StringKeys.NotificationVaultLockedTitle), Body = strings.GetString(StringKeys.NotificationVaultLockedText), IsRead = true };
    }

    /// <summary>
    /// The first time the window hides: a Windows notification that Bastion still runs.
    /// </summary>
    public static NotificationRecord StillRunning(ILocalizedStrings strings)
    {
        NotificationAction settings = new NotificationAction { Text = strings.GetString(StringKeys.BackgroundNoticeButton), Command = NotificationCommand.OpenPage, Argument = SettingsPage };
        return new NotificationRecord { Topic = NotificationTopic.App, Level = NotificationLevel.Simple, Title = strings.GetString(StringKeys.BackgroundNoticeTitle), Body = strings.GetString(StringKeys.BackgroundNoticeText), Actions = [settings] };
    }

    /// <summary>
    /// The last automatic scan's result, which the background program already showed as a
    /// Windows notification; history keeps it once, at the time the scan finished. Null
    /// when there is none or it is old.
    /// </summary>
    public static NotificationRecord? ScanFinished(AutoScanSummary? summary, DateTimeOffset now, ILocalizedStrings strings)
    {
        if (summary == null || summary.FinishedAt == default || now - summary.FinishedAt > scanAge)
            return null;

        NotificationAction open = new NotificationAction { Text = strings.GetString(StringKeys.NotificationOpenClean), Command = NotificationCommand.OpenPage, Argument = CleanPage };
        string key = ScanKeyPrefix + summary.FinishedAt.UtcTicks.ToString(CultureInfo.InvariantCulture);
        return new NotificationRecord { Topic = NotificationTopic.Scan, Level = NotificationLevel.Quiet, Title = AutoScanNotificationText.Title(summary), Body = AutoScanNotificationText.Body(summary), CreatedAt = summary.FinishedAt, Actions = [open], SourceKey = key };
    }
    #endregion
}
