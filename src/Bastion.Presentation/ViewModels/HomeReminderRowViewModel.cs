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

    /// <summary>
    /// The first letter of the title, shown in the round badge before it.
    /// </summary>
    public string Initial
    {
        get
        {
            string trimmed = Title.TrimStart();
            return trimmed.Length == 0 ? string.Empty : char.ToUpper(trimmed[0], System.Globalization.CultureInfo.CurrentCulture).ToString();
        }
    }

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
