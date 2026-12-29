using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Presentation.Services;

/// <summary>
/// Bastion's own notifications: every one goes into Notification history, newest first,
/// at most 50. How it is shown depends on its level: Quiet ones only there, Simple ones as
/// a Windows notification, and Important and Critical ones as Bastion's card above the
/// clock, or as a Windows notification when cards are turned off.
///
/// A card waits while Windows holds notifications back: always for Do not disturb, and for
/// a game or full-screen app while Quiet during games and full-screen apps is on. Waiting
/// cards are let out by <see cref="Tick"/>, which the app calls each second.
/// </summary>
public sealed class NotificationCenter
{
    #region Constants
    public const int HistoryLimit = 50;
    #endregion

    #region Fields
    private readonly INotificationHistoryStore store;
    private readonly ISettingsStore settingsStore;
    private readonly INotificationQuietState quietState;
    private readonly TimeProvider time;
    private readonly List<NotificationRecord> records = [];
    private readonly Queue<NotificationRecord> waiting = new Queue<NotificationRecord>();
    private bool isLoaded;
    #endregion

    #region Properties
    public IReadOnlyList<NotificationRecord> Records
    {
        get
        {
            EnsureLoaded();
            return records;
        }
    }

    public int UnreadCount
    {
        get
        {
            EnsureLoaded();
            return records.Count(record => !record.IsRead);
        }
    }

    public int WaitingCount
    {
        get
        {
            return waiting.Count;
        }
    }
    #endregion

    #region Events
    /// <summary>
    /// History changed: a notification came, was read, or history was cleared.
    /// </summary>
    public event EventHandler? Changed;

    public event EventHandler<NotificationRecord>? CardRequested;

    public event EventHandler<NotificationRecord>? ToastRequested;
    #endregion

    public NotificationCenter(INotificationHistoryStore store, ISettingsStore settingsStore, INotificationQuietState quietState, TimeProvider time)
    {
        this.store = store;
        this.settingsStore = settingsStore;
        this.quietState = quietState;
        this.time = time;
    }

    #region Public Methods
    /// <summary>
    /// Adds a notification and shows it as its level says. One with the same source key as
    /// a notification already kept is the same event and is not added again; null then.
    /// </summary>
    public NotificationRecord? Post(NotificationRecord notification)
    {
        EnsureLoaded();

        if (notification.SourceKey.Length > 0 && records.Any(record => string.Equals(record.SourceKey, notification.SourceKey, StringComparison.Ordinal)))
            return null;

        NotificationRecord record = notification.CreatedAt == default ? notification with { CreatedAt = time.GetLocalNow() } : notification;
        // In time order, newest first, as one that happened earlier is added later when
        // Bastion learns of it at its next start, like an automatic scan's result.
        int index = records.FindIndex(other => other.CreatedAt <= record.CreatedAt);
        records.Insert(index < 0 ? records.Count : index, record);

        if (records.Count > HistoryLimit)
            records.RemoveRange(HistoryLimit, records.Count - HistoryLimit);

        Save();
        Show(record);
        return record;
    }

    /// <summary>
    /// Lets out the cards that waited, once Windows no longer holds notifications back.
    /// </summary>
    public void Tick()
    {
        while (waiting.Count > 0 && !IsQuiet())
            CardRequested?.Invoke(this, waiting.Dequeue());
    }

    public void MarkRead(Guid id)
    {
        EnsureLoaded();
        int index = records.FindIndex(record => record.Id == id);

        if (index < 0 || records[index].IsRead)
            return;

        records[index] = records[index] with { IsRead = true };
        Save();
    }

    public void MarkAllRead()
    {
        EnsureLoaded();

        if (records.All(record => record.IsRead))
            return;

        for (int i = 0; i < records.Count; i++)
            records[i] = records[i] with { IsRead = true };

        Save();
    }

    public void Clear()
    {
        EnsureLoaded();
        records.Clear();
        waiting.Clear();
        Save();
    }
    #endregion

    #region Private Methods
    private void EnsureLoaded()
    {
        if (isLoaded)
            return;

        isLoaded = true;
        records.AddRange(store.Load().OrderByDescending(record => record.CreatedAt).Take(HistoryLimit));
    }

    private void Show(NotificationRecord record)
    {
        if (record.Level == NotificationLevel.Quiet)
            return;

        if (record.Level == NotificationLevel.Simple || !settingsStore.Load().NotificationCards)
        {
            ToastRequested?.Invoke(this, record);
            return;
        }

        if (IsQuiet())
        {
            waiting.Enqueue(record);
            return;
        }

        CardRequested?.Invoke(this, record);
    }

    private bool IsQuiet()
    {
        NotificationQuiet quiet = quietState.Read();

        if (quiet == NotificationQuiet.DoNotDisturb)
            return true;

        return quiet == NotificationQuiet.FullScreen && settingsStore.Load().QuietDuringFullScreen;
    }

    /// <summary>
    /// A history that cannot be saved still shows; it is written again with the next change.
    /// </summary>
    private void Save()
    {
        try
        {
            store.Save(records);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
    #endregion
}
