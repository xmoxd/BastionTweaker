using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Bastion's card above the clock (Figma: Notification card). An Important card closes
/// after ten seconds, a count that stops while the pointer is on the card and starts again
/// when it leaves; a Critical card stays until it is closed or an action is chosen.
/// Choosing an action marks the notification read and closes the card.
/// </summary>
public sealed partial class NotificationCardViewModel : ObservableObject
{
    #region Constants
    public const string ChevronDown = "\uE70D";
    public const string ChevronUp = "\uE70E";
    #endregion

    #region Static Fields
    private static readonly TimeSpan importantShowTime = TimeSpan.FromSeconds(10);
    #endregion

    #region Fields
    private readonly NotificationCenter center;
    private readonly INotificationActionRunner runner;
    private readonly DisplayFormatter formatter;
    private TimeSpan shownFor;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailsToggleText))]
    [NotifyPropertyChangedFor(nameof(DetailsToggleGlyph))]
    public partial bool IsDetailsOpen { get; set; }

    [ObservableProperty]
    public partial bool IsClosed { get; set; }
    #endregion

    #region Properties
    public NotificationRecord Record { get; }

    public string AppName { get; }

    public string TimeText { get; }

    public string Glyph { get; }

    public bool IsWarning { get; }

    /// <summary>
    /// The accent bar and icon, for any card that is not a warning.
    /// </summary>
    public bool IsInformation
    {
        get
        {
            return !IsWarning;
        }
    }

    public bool IsCritical
    {
        get
        {
            return Record.Level == NotificationLevel.Critical;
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

    public string Details
    {
        get
        {
            return Record.Details;
        }
    }

    public bool HasDetails
    {
        get
        {
            return Record.Details.Length > 0;
        }
    }

    public string DetailsToggleText
    {
        get
        {
            return formatter.GetString(IsDetailsOpen ? StringKeys.NotificationHideDetails : StringKeys.NotificationShowDetails);
        }
    }

    public string DetailsToggleGlyph
    {
        get
        {
            return IsDetailsOpen ? ChevronUp : ChevronDown;
        }
    }

    public IReadOnlyList<NotificationButtonViewModel> Buttons { get; }

    public bool HasButtons
    {
        get
        {
            return Buttons.Count > 0;
        }
    }

    /// <summary>
    /// The pointer rests on the card, which holds an Important card open.
    /// </summary>
    public bool IsPointerOver { get; private set; }
    #endregion

    public NotificationCardViewModel(NotificationRecord record, NotificationCenter center, INotificationActionRunner runner, ILocalizedStrings strings)
    {
        Record = record;
        this.center = center;
        this.runner = runner;
        formatter = new DisplayFormatter(strings);
        AppName = formatter.GetString(StringKeys.NotificationAppName);
        TimeText = formatter.GetString(StringKeys.NotificationNow);
        Glyph = NotificationGlyphs.For(record);
        IsWarning = NotificationGlyphs.IsWarning(record);
        Buttons = record.Actions.Select((action, index) => new NotificationButtonViewModel(action, index == 0, RunAsync)).ToList();
    }

    #region Public Methods
    /// <summary>
    /// Counts the time the card has been shown; true once an Important card should close.
    /// </summary>
    public bool Advance(TimeSpan elapsed)
    {
        if (IsClosed)
            return true;

        if (IsCritical || IsPointerOver)
            return false;

        shownFor += elapsed;

        if (shownFor < importantShowTime)
            return false;

        IsClosed = true;
        return true;
    }

    public void PointerEntered()
    {
        IsPointerOver = true;
    }

    /// <summary>
    /// The count starts again, so the person has the whole time after looking away.
    /// </summary>
    public void PointerExited()
    {
        IsPointerOver = false;
        shownFor = TimeSpan.Zero;
    }
    #endregion

    #region Private Methods
    private async Task RunAsync(NotificationAction action)
    {
        center.MarkRead(Record.Id);
        IsClosed = true;

        if (action.Command != NotificationCommand.Dismiss)
            await runner.RunAsync(action);
    }

    [RelayCommand]
    private void ToggleDetails()
    {
        IsDetailsOpen = !IsDetailsOpen;
    }

    [RelayCommand]
    private void Close()
    {
        IsClosed = true;
    }
    #endregion
}
