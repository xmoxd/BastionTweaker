using System.Globalization;
using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// The reminders of both personal pages as Windows notifications after a real sign-in:
/// the installed sign-in task reads the reminder list Bastion left and shows what is due,
/// with no console window at any moment. Before signing out, the list and the task must
/// be there; afterwards the free trial, the renewal and the vault's expiring certificate
/// must each be in the notification centre.
/// </summary>
public static class PersonalSteps
{
    #region Constants
    public const string Area = "Reminders";
    private const string SignedOutKey = "personal.signedout";
    private static readonly TimeSpan NotifyLimit = TimeSpan.FromMinutes(6);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("reminders-sign-out", Area, "The reminder list and the sign-in task are there; then the user signs out", BeforeSignOut) { Break = StepBreak.SignOut },
            new E2EStep("reminders-sign-in", Area, "After signing in, the trial, renewal and vault reminders are shown as notifications", AfterSignIn) { Limit = TimeSpan.FromMinutes(10) },
        ];
    }

    private static Task BeforeSignOut(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed, so there is no sign-in task to show reminders.");

        string list = Path.Join(PersonalFolders.Subscriptions(), "reminders.dat");
        context.Check(File.Exists(list), $"{list} is missing; Bastion did not leave the reminder list.");
        context.Check(TaskProbe.Exists(BastionInstall.SignInTask), "The sign-in task is missing although there are reminders to show.");
        context.Check(string.Equals(PersonalFolders.Owner(list), PersonalFolders.UserSid(), StringComparison.OrdinalIgnoreCase), "The reminder list does not belong to the signed-in user.");
        context.Pass("the reminder list and the sign-in task are there");
        SettingsSteps.ClearNotifications(context);
        context.CloseApp();
        context.Set(SignedOutKey, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        return Task.CompletedTask;
    }

    private static Task AfterSignIn(StepContext context)
    {
        string? mark = context.TryGet(SignedOutKey);

        if (mark == null)
            context.Skip("The sign-out step did not run.");

        DateTime signedOut = DateTime.Parse(mark!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        string shown = Path.Join(PersonalFolders.Subscriptions(), "reminders-shown.dat");

        string[] expected =
        [
            context.Text("Reminder_TrialTomorrow", SubscriptionSteps.TrialName),
            context.Text("Reminder_RenewsInDays", SubscriptionSteps.RenewalName, 3),
            context.Text("Reminder_VaultTomorrowOne"),
        ];

        // The runner starts within the minute the task waits after sign-in, so the watch sees
        // the task start, read the list and show the notifications.
        using (ConsoleWatch watch = new ConsoleWatch())
        {
            context.Eventually(() => File.Exists(shown) && File.GetLastWriteTimeUtc(shown) > signedOut, NotifyLimit, "the sign-in task to show the reminders (it starts a minute after sign-in)");
            Thread.Sleep(TimeSpan.FromSeconds(3));

            foreach (string title in expected)
            {
                string toast = SettingsSteps.ExpectNotification(context, text => text.Contains(title, StringComparison.Ordinal), $"The notification '{title}'");
                context.Check(!toast.Contains(VaultSteps.TokenTitle, StringComparison.Ordinal) && !toast.Contains(VaultSteps.CertificateTitle, StringComparison.Ordinal), "A vault notification names the item.");
                context.Pass($"notification: {title}");
            }

            context.Check(watch.Seen().Count == 0, $"A console window appeared while the reminders were shown: {string.Join(", ", watch.Seen())}");
            context.Pass("no console window appeared");
        }

        context.Pass("the shown reminders are recorded, so the next sign-in does not repeat them");
        return Task.CompletedTask;
    }
    #endregion
}
