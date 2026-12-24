using System.Text.Json.Nodes;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Persistence;

namespace Bastion.Core.Services;

/// <summary>
/// The formats of the files kept in the person's own profile. Version 1 is the first
/// versioned format (0.5.1); before it the lists were bare and the shown reminders were
/// plain lines of text. The subscriptions file always carried its own "Version" field,
/// which stays its format version.
/// </summary>
public static class PersonalDataFormats
{
    #region Constants
    public const int CurrentVersion = 1;
    #endregion

    #region Static Fields
    public static readonly DataFormat<SubscriptionBook> Subscriptions = new DataFormat<SubscriptionBook>(DataKind.Subscriptions, SubscriptionBook.CurrentVersion, SubscriptionJsonContext.Default.SubscriptionBook, []) { VersionProperty = nameof(SubscriptionBook.Version) };

    public static readonly DataFormat<List<ScheduledReminder>> Reminders = new DataFormat<List<ScheduledReminder>>(DataKind.Reminders, CurrentVersion, SubscriptionJsonContext.Default.ListScheduledReminder, []);

    public static readonly DataFormat<List<string>> ShownReminders = new DataFormat<List<string>>(DataKind.ShownReminders, CurrentVersion, SubscriptionJsonContext.Default.ListString, []) { ReadLegacyText = ReadShownLines };

    public static readonly DataFormat<List<PersonalChange>> PersonalHistory = new DataFormat<List<PersonalChange>>(DataKind.PersonalHistory, CurrentVersion, SubscriptionJsonContext.Default.ListPersonalChange, []);
    #endregion

    #region Static Methods
    /// <summary>
    /// Before 0.5.1 the shown reminders were their ids, one per line.
    /// </summary>
    private static JsonArray ReadShownLines(string text)
    {
        JsonArray lines = [];

        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            lines.Add(line);

        return lines;
    }
    #endregion
}
