using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One cell of the month grid: the day number, whether it belongs to the month shown,
/// today's circle, the selection, the renewals that fall on it and what they add up to.
/// </summary>
public sealed partial class CalendarDayViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
    #endregion

    #region Properties
    public DateOnly Date { get; }

    public string DayText
    {
        get
        {
            return Date.Day.ToString(System.Globalization.CultureInfo.CurrentCulture);
        }
    }

    public bool IsInMonth { get; }

    public bool IsToday { get; }

    public IReadOnlyList<CalendarChipViewModel> Chips { get; }

    /// <summary>
    /// What the day's charges add up to, without the currency; empty on a day with none.
    /// </summary>
    public string TotalText { get; }

    /// <summary>
    /// The colour of the day's first charge, or -1 on a day with none.
    /// </summary>
    public int ColorIndex
    {
        get
        {
            return Chips.Count == 0 ? -1 : Chips[0].ColorIndex;
        }
    }

    public string MoreText { get; }

    public bool HasMore
    {
        get
        {
            return MoreText.Length > 0;
        }
    }
    #endregion

    public CalendarDayViewModel(DateOnly date, bool isInMonth, bool isToday, IReadOnlyList<CalendarChipViewModel> chips, string totalText, string moreText)
    {
        Date = date;
        IsInMonth = isInMonth;
        IsToday = isToday;
        Chips = chips;
        TotalText = totalText;
        MoreText = moreText;
    }
}
