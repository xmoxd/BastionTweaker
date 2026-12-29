using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Bastion.App.SampleData;

/// <summary>
/// Notification history on the fictional PC, as the Figma frame shows it: this morning's
/// automatic scan, unread, the vault locked when Bastion was hidden, and yesterday's
/// scan. --sample-card or --sample-critical-card, beside --sample-data, also shows a card
/// so its look can be checked.
/// </summary>
public static class SampleNotifications
{
    #region Constants
    public const string CardSwitch = "--sample-card";
    public const string CriticalCardSwitch = "--sample-critical-card";
    #endregion

    #region Static Methods
    public static void Seed(IServiceProvider services, DateTimeOffset now)
    {
        DateTimeOffset today = new DateTimeOffset(now.ToLocalTime().Date, now.ToLocalTime().Offset);
        NotificationAction openClean = new NotificationAction { Text = "Open Clean", Command = NotificationCommand.OpenPage, Argument = "clean" };
        List<NotificationRecord> records =
        [
            new NotificationRecord { Topic = NotificationTopic.Scan, Level = NotificationLevel.Quiet, Title = "Automatic scan finished", Body = "2.4 GB can be cleaned safely. 3 items need a look.", CreatedAt = today.AddHours(8), Actions = [openClean] },
            new NotificationRecord { Topic = NotificationTopic.Vault, Level = NotificationLevel.Quiet, Title = "Vault locked", Body = "Bastion was hidden in the notification area.", CreatedAt = today.AddHours(7).AddMinutes(55), IsRead = true },
            new NotificationRecord { Topic = NotificationTopic.Scan, Level = NotificationLevel.Quiet, Title = "Automatic scan finished", Body = "1.1 GB can be cleaned safely.", CreatedAt = today.AddDays(-1).AddHours(8), Actions = [openClean], IsRead = true }
        ];
        services.GetRequiredService<INotificationHistoryStore>().Save(records);
    }

    public static void PostCards(IServiceProvider services, IReadOnlyList<string> arguments)
    {
        NotificationCenter center = services.GetRequiredService<NotificationCenter>();

        if (arguments.Contains(CardSwitch, StringComparer.OrdinalIgnoreCase))
        {
            center.Post(new NotificationRecord
            {
                Topic = NotificationTopic.Scan,
                Level = NotificationLevel.Important,
                Title = "Automatic scan finished",
                Body = "4.3 GB can be cleaned safely. 3 items need a look.",
                Details = "The safe items are temporary files and caches. The three to look at are large downloads in C:\\Users\\alex\\Downloads.",
                Actions = [new NotificationAction { Text = "Open Clean", Command = NotificationCommand.OpenPage, Argument = "clean" }, new NotificationAction { Text = "Later", Command = NotificationCommand.Dismiss }]
            });
        }

        if (arguments.Contains(CriticalCardSwitch, StringComparer.OrdinalIgnoreCase))
        {
            center.Post(new NotificationRecord
            {
                Topic = NotificationTopic.Problem,
                Level = NotificationLevel.Critical,
                Title = "Automatic scans stopped",
                Body = "Windows removed Bastion's scheduled task. Set it up again from Settings.",
                Details = "The task \\Bastion Tweaker\\Scan at sign-in is missing. Turning Scan when I sign in off and on again makes it again.",
                Actions = [new NotificationAction { Text = "Open Settings", Command = NotificationCommand.OpenPage, Argument = "settings" }, new NotificationAction { Text = "Later", Command = NotificationCommand.Dismiss }]
            });
        }
    }
    #endregion
}
