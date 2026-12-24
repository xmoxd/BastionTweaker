using System.Text.Json;
using Bastion.Core.Models;
using Bastion.Core.Persistence;

namespace Bastion.Core.Services;

/// <summary>
/// The reminder list the app leaves for the sign-in task: only the dates and the finished
/// notification text. The task reads it as untrusted: a size limit, a count limit, text
/// limits, and control characters removed before anything is shown.
/// </summary>
public static class ReminderListCodec
{
    #region Constants
    public const int MaximumBytes = 1024 * 1024;
    public const int MaximumReminders = 500;
    public const int MaximumTitleLength = 120;
    public const int MaximumBodyLength = 400;
    private const int MaximumIdLength = 100;
    #endregion

    #region Static Methods
    public static byte[] Serialize(IReadOnlyList<ScheduledReminder> reminders)
    {
        return DataFileReader.Write(PersonalDataFormats.Reminders, [.. reminders.Take(MaximumReminders)]);
    }

    public static List<ScheduledReminder> Parse(ReadOnlySpan<byte> json)
    {
        return TryParse(json) ?? [];
    }

    /// <summary>
    /// Null when the file cannot be read at all, so the caller can set it aside; entries
    /// that break the limits are dropped from a file that can.
    /// </summary>
    public static List<ScheduledReminder>? TryParse(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaximumBytes)
            return null;

        List<ScheduledReminder>? reminders = DataFileReader.Read(PersonalDataFormats.Reminders, json).Value;

        if (reminders == null)
            return null;

        List<ScheduledReminder> clean = [];

        foreach (ScheduledReminder? reminder in reminders.Take(MaximumReminders))
        {
            if (reminder?.Id == null || reminder.Title == null || reminder.Body == null || reminder.Id.Length > MaximumIdLength)
                continue;

            clean.Add(reminder with { Title = Clean(reminder.Title, MaximumTitleLength), Body = Clean(reminder.Body, MaximumBodyLength) });
        }

        return clean;
    }

    private static string Clean(string text, int limit)
    {
        string plain = new string([.. text.Where(character => !char.IsControl(character))]);
        return plain.Length <= limit ? plain : plain[..limit];
    }
    #endregion
}
