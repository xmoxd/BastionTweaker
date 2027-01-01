using Bastion.Core.Enums;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A subscription on a day of the calendar, in its own colour. A payment already made has a
/// check mark, and a skipped one or the end of a cancelled one is shown more quietly. A wide
/// day has room for the amount too.
/// </summary>
public sealed class CalendarChipViewModel
{
    #region Properties
    public string Text { get; }

    public ChargeKind Kind { get; }

    public int ColorIndex { get; }

    public string AmountText { get; }

    public bool HasAmount
    {
        get
        {
            return AmountText.Length > 0;
        }
    }

    public bool IsPaid
    {
        get
        {
            return Kind == ChargeKind.Paid;
        }
    }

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
            return Kind is ChargeKind.Ends or ChargeKind.Skipped;
        }
    }
    #endregion

    public CalendarChipViewModel(string text, ChargeKind kind, int colorIndex, string amountText)
    {
        Text = text;
        Kind = kind;
        ColorIndex = colorIndex;
        AmountText = amountText;
    }
}
