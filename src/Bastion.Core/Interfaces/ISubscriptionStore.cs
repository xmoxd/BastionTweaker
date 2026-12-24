using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Where one Windows user's subscriptions and reminders are kept. The Windows store keeps
/// them in that person's profile, protected with Windows data protection for them, and
/// does every file operation with their rights.
/// </summary>
public interface ISubscriptionStore
{
    /// <summary>
    /// The saved subscriptions, an empty book when there are none yet, or null with
    /// <paramref name="problem"/> saying why the file could not be used.
    /// </summary>
    public SubscriptionBook? Load(out string? problem);

    public void Save(SubscriptionBook book);

    /// <summary>
    /// The finished notification texts for the sign-in task.
    /// </summary>
    public void SaveReminders(IReadOnlyList<ScheduledReminder> reminders);

    public IReadOnlyList<ScheduledReminder> LoadReminders();

    public IReadOnlySet<string> LoadShownReminders();

    public void SaveShownReminders(IReadOnlyCollection<string> ids);

    public string ReadTextFile(string path, int maximumCharacters);

    public void WriteTextFile(string path, string text);
}
