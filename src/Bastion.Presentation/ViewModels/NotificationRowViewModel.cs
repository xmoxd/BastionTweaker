using Bastion.Core.Models;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One line of Notification history: its icon, title, time, text, a dot while unread,
/// and its main action as a link.
/// </summary>
public sealed partial class NotificationRowViewModel
{
    #region Fields
    private readonly Func<NotificationRowViewModel, Task> run;
    #endregion

    #region Properties
    public NotificationRecord Record { get; }

    public string Glyph { get; }

    public bool IsWarning { get; }

    public bool IsInformation
    {
        get
        {
            return !IsWarning;
        }
    }

    public string Title
    {
        get
        {
            return Record.Title;
        }
    }

    public string Body
    {
        get
        {
            return Record.Body;
        }
    }

    public string TimeText { get; }

    public bool IsUnread
    {
        get
        {
            return !Record.IsRead;
        }
    }

    public string ActionText
    {
        get
        {
            return Record.Actions.Count > 0 ? Record.Actions[0].Text : string.Empty;
        }
    }

    public bool HasAction
    {
        get
        {
            return Record.Actions.Count > 0;
        }
    }
    #endregion

    public NotificationRowViewModel(NotificationRecord record, string timeText, Func<NotificationRowViewModel, Task> run)
    {
        Record = record;
        TimeText = timeText;
        this.run = run;
        Glyph = NotificationGlyphs.For(record);
        IsWarning = NotificationGlyphs.IsWarning(record);
    }

    #region Private Methods
    [RelayCommand]
    private Task RunActionAsync()
    {
        return run(this);
    }
    #endregion
}
