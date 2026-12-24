using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Presentation.Services;

/// <summary>
/// Writes the reminders the sign-in task shows as Windows notifications, as finished
/// texts, so the task reads nothing else. Subscription reminders name the subscription;
/// vault reminders give only a count, from the expiry dates kept in the vault's settings,
/// since item titles are not readable while the vault is locked.
///
/// Flow: read the subscriptions and the vault's expiry dates → plan the next 60 days →
/// write the texts to the reminder list → keep the sign-in task only while there is
/// something to show.
/// </summary>
public sealed class ReminderPublisher
{
    #region Constants
    public const int PlannedDays = 60;
    #endregion

    #region Fields
    private readonly ISubscriptionStore store;
    private readonly IVaultStorage vaultStorage;
    private readonly AutoScanManager autoScan;
    private readonly TimeProvider timeProvider;
    private readonly DisplayFormatter formatter;
    #endregion

    public ReminderPublisher(ISubscriptionStore store, IVaultStorage vaultStorage, AutoScanManager autoScan, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.store = store;
        this.vaultStorage = vaultStorage;
        this.autoScan = autoScan;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
    }

    #region Public Methods
    /// <summary>
    /// Plans and writes the reminders. Returns false when the files could not be read or
    /// written; reminders are a convenience and never stop the page that asked.
    /// </summary>
    public bool Publish()
    {
        try
        {
            SubscriptionBook book = store.Load(out _) ?? new SubscriptionBook();
            byte[]? settingsBytes = vaultStorage.ReadSettings();
            VaultSettings settings = settingsBytes == null ? new VaultSettings() : VaultSettingsCodec.Parse(settingsBytes);
            DateOnly today = DateOnly.FromDateTime(timeProvider.GetLocalNow().Date);
            IEnumerable<DateOnly> expiries = settings.ExpiryDates.Select(date => DateOnly.FromDateTime(date.ToLocalTime().Date));
            List<ScheduledReminder> reminders = [.. ReminderPlanner.Plan(book.Subscriptions, expiries, today, PlannedDays).Select(Text)];
            store.SaveReminders(reminders);
            autoScan.SetReminders(reminders.Count > 0);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// The notification text for one planned reminder.
    /// </summary>
    public ScheduledReminder Text(PlannedReminder reminder)
    {
        string amount = formatter.Format(StringKeys.SubscriptionsAmount, reminder.Amount.ToString("N2", CultureInfo.CurrentCulture), reminder.Currency);
        string date = formatter.FormatLongDate(reminder.DueOn);
        return reminder.Kind switch
        {
            ReminderKind.Renewal => new ScheduledReminder(reminder.Id, reminder.ShowOn, formatter.Format(InDays(reminder.DaysBefore, StringKeys.ReminderRenewsToday, StringKeys.ReminderRenewsTomorrow, StringKeys.ReminderRenewsInDays), reminder.SubscriptionName, reminder.DaysBefore), string.IsNullOrWhiteSpace(reminder.PaymentMethod) ? formatter.Format(StringKeys.ReminderRenewsBody, amount, date) : formatter.Format(StringKeys.ReminderRenewsBodyPaidWith, amount, date, reminder.PaymentMethod)),
            ReminderKind.TrialEnd => new ScheduledReminder(reminder.Id, reminder.ShowOn, formatter.Format(InDays(reminder.DaysBefore, StringKeys.ReminderTrialToday, StringKeys.ReminderTrialTomorrow, StringKeys.ReminderTrialInDays), reminder.SubscriptionName, reminder.DaysBefore), formatter.Format(StringKeys.ReminderTrialBody, amount, date)),
            _ => new ScheduledReminder(reminder.Id, reminder.ShowOn, VaultTitle(reminder), formatter.GetString(StringKeys.ReminderVaultBody))
        };
    }
    #endregion

    #region Private Methods
    private string VaultTitle(PlannedReminder reminder)
    {
        if (reminder.DaysBefore <= 1)
            return reminder.Count == 1 ? formatter.GetString(StringKeys.ReminderVaultTomorrowOne) : formatter.Format(StringKeys.ReminderVaultTomorrowOther, reminder.Count);

        return reminder.Count == 1 ? formatter.Format(StringKeys.ReminderVaultInDaysOne, reminder.DaysBefore) : formatter.Format(StringKeys.ReminderVaultInDaysOther, reminder.Count, reminder.DaysBefore);
    }
    #endregion

    #region Static Methods
    private static string InDays(int days, string todayKey, string tomorrowKey, string otherKey)
    {
        if (days <= 0)
            return todayKey;

        return days == 1 ? tomorrowKey : otherKey;
    }
    #endregion
}
