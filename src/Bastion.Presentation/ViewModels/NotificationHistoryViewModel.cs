using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Notification history behind the bell in the title bar (Figma: Notification history):
/// grouped by day, newest first, with Mark all as read, Clear all and Notification
/// settings. Choosing a line's link marks it read and does what it says.
/// </summary>
public sealed partial class NotificationHistoryViewModel : ObservableObject
{
    #region Constants
    private const string TimeFormat = "HH:mm";
    private const string DateFormat = "d MMMM";
    private const string SettingsPage = "settings";
    #endregion

    #region Fields
    private readonly NotificationCenter center;
    private readonly INotificationActionRunner runner;
    private readonly TimeProvider time;
    private readonly DisplayFormatter formatter;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread))]
    public partial int UnreadCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotifications))]
    public partial bool IsEmpty { get; set; } = true;
    #endregion

    #region Properties
    public ObservableCollection<NotificationGroupViewModel> Groups { get; } = [];

    public bool HasUnread
    {
        get
        {
            return UnreadCount > 0;
        }
    }

    public bool HasNotifications
    {
        get
        {
            return !IsEmpty;
        }
    }

    /// <summary>
    /// "2 new", beside Notifications in the notification area icon's menu.
    /// </summary>
    public string UnreadText
    {
        get
        {
            return UnreadCount > 0 ? formatter.Format(StringKeys.NotificationsNewCount, UnreadCount) : string.Empty;
        }
    }
    #endregion

    public NotificationHistoryViewModel(NotificationCenter center, INotificationActionRunner runner, TimeProvider time, ILocalizedStrings strings)
    {
        this.center = center;
        this.runner = runner;
        this.time = time;
        formatter = new DisplayFormatter(strings);
        center.Changed += OnCenterChanged;
        Refresh();
    }

    #region Public Methods
    public void Refresh()
    {
        DateTime today = time.GetLocalNow().Date;
        Groups.Clear();

        foreach (IGrouping<DateTime, NotificationRecord> day in center.Records.GroupBy(record => record.CreatedAt.ToLocalTime().Date))
        {
            List<NotificationRowViewModel> rows = day.Select(record => new NotificationRowViewModel(record, record.CreatedAt.ToLocalTime().ToString(TimeFormat, CultureInfo.CurrentCulture), RunAsync)).ToList();
            Groups.Add(new NotificationGroupViewModel(DayHeader(day.Key, today), rows));
        }

        UnreadCount = center.UnreadCount;
        IsEmpty = Groups.Count == 0;
        OnPropertyChanged(nameof(UnreadText));
    }
    #endregion

    #region Private Methods
    private string DayHeader(DateTime day, DateTime today)
    {
        if (day == today)
            return formatter.GetString(StringKeys.NotificationsToday);

        if (day == today.AddDays(-1))
            return formatter.GetString(StringKeys.NotificationsYesterday);

        return day.ToString(DateFormat, CultureInfo.CurrentCulture);
    }

    private async Task RunAsync(NotificationRowViewModel row)
    {
        center.MarkRead(row.Record.Id);

        if (row.HasAction && row.Record.Actions[0].Command != NotificationCommand.Dismiss)
            await runner.RunAsync(row.Record.Actions[0]);
    }

    [RelayCommand]
    private void MarkAllRead()
    {
        center.MarkAllRead();
    }

    [RelayCommand]
    private void ClearAll()
    {
        center.Clear();
    }

    [RelayCommand]
    private Task OpenSettingsAsync()
    {
        return runner.RunAsync(new NotificationAction { Command = NotificationCommand.OpenPage, Argument = SettingsPage });
    }
    #endregion

    #region Event Handlers
    private void OnCenterChanged(object? sender, EventArgs e)
    {
        Refresh();
    }
    #endregion
}
