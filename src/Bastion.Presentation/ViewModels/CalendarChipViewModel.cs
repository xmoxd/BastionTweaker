using Bastion.Core.Enums;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A subscription's name on a day of the calendar. A trial's first charge is shown in
/// yellow, the end of a cancelled one and recorded charges more quietly.
/// </summary>
public sealed class CalendarChipViewModel
{
    #region Properties
    public string Text { get; }

    public ChargeKind Kind { get; }

    public bool IsFirstCharge
    {
        get
        {
            return Kind == ChargeKind.FirstCharge;
        }
    }

    public bool IsQuiet
    {
        get
        {
            return Kind is ChargeKind.Ends or ChargeKind.Paid or ChargeKind.Skipped;
        }
    }
    #endregion

    public CalendarChipViewModel(string text, ChargeKind kind)
    {
        Text = text;
        Kind = kind;
    }
}
