using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.AutoScan;

namespace Bastion.Windows.Subscriptions;

/// <summary>
/// Shows the reminders whose day has come as Windows notifications, from the list the app
/// left in the person's profile, and remembers which were shown.
/// </summary>
public sealed class ReminderNotifier
{
    #region Fields
    private readonly ISubscriptionStore store;
    private readonly TimeProvider timeProvider;
    #endregion

    public ReminderNotifier(ISubscriptionStore store, TimeProvider timeProvider)
    {
        this.store = store;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public int ShowDue()
    {
        IReadOnlyList<ScheduledReminder> reminders = store.LoadReminders();

        if (reminders.Count == 0)
            return 0;

        IReadOnlySet<string> shown = store.LoadShownReminders();
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        List<ScheduledReminder> due = ReminderSelection.DueNow(reminders, shown, today);

        foreach (ScheduledReminder reminder in due)
            ToastNotifier.Show(reminder.Title, reminder.Body);

        if (due.Count > 0)
            store.SaveShownReminders(ReminderSelection.KeepShown(reminders, shown, due));

        return due.Count;
    }
    #endregion
}
