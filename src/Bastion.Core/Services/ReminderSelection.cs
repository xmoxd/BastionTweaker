using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Which saved reminders to show now: those whose day has come in the last few days and
/// that were not shown before, a handful at a time so a long absence does not flood the
/// screen.
/// </summary>
public static class ReminderSelection
{
    #region Constants
    public const int MaximumAtOnce = 5;
    private const int LateDays = 3;
    #endregion

    #region Static Methods
    public static List<ScheduledReminder> DueNow(IEnumerable<ScheduledReminder> reminders, IReadOnlySet<string> shown, DateOnly today)
    {
        DateOnly earliest = today.AddDays(-LateDays);
        return [.. reminders.Where(reminder => reminder.ShowOn <= today && reminder.ShowOn >= earliest && !shown.Contains(reminder.Id)).OrderBy(reminder => reminder.ShowOn).Take(MaximumAtOnce)];
    }

    /// <summary>
    /// The shown list to keep: what was just shown plus what is still in the reminder list.
    /// </summary>
    public static List<string> KeepShown(IEnumerable<ScheduledReminder> reminders, IReadOnlySet<string> shown, IEnumerable<ScheduledReminder> justShown)
    {
        HashSet<string> current = new HashSet<string>(reminders.Select(reminder => reminder.Id), StringComparer.Ordinal);
        return [.. shown.Where(current.Contains).Concat(justShown.Select(reminder => reminder.Id)).Distinct(StringComparer.Ordinal)];
    }
    #endregion
}
