using Bastion.Presentation.Enums;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One line on Home's "Due soon" or "Expiring soon" card: what it is and when.
/// </summary>
public sealed class HomeReminderRowViewModel
{
    #region Properties
    public string Title { get; }

    public string When { get; }

    public ReminderTone Tone { get; }

    public bool IsPlain
    {
        get
        {
            return Tone == ReminderTone.Plain;
        }
    }

    public bool IsCaution
    {
        get
        {
            return Tone == ReminderTone.Caution;
        }
    }

    public bool IsCritical
    {
        get
        {
            return Tone == ReminderTone.Critical;
        }
    }
    #endregion

    public HomeReminderRowViewModel(string title, string when, ReminderTone tone)
    {
        Title = title;
        When = when;
        Tone = tone;
    }
}
