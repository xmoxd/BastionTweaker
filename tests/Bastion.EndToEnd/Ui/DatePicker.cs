using System.Globalization;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// A CalendarDatePicker, used as a person would: open it, move to the month, click the day.
/// The calendar names each day with the full date, so the day is found by that name.
/// </summary>
public static class DatePicker
{
    #region Constants
    private const int MaxMonthMoves = 24;
    private const int LastLowDay = 14;
    private const int MaxShownNames = 24;
    private const int MaxCalendarDepth = 8;
    #endregion

    #region Static Methods
    public static void Choose(BastionApp app, string pickerId, DateTime date)
    {
        AutomationElement picker = app.Find(pickerId);
        app.Click(picker);
        Thread.Sleep(700);

        DateTime wanted = new DateTime(date.Year, date.Month, 1);
        DateTime? shown = null;

        for (int move = 0; move <= MaxMonthMoves; move++)
        {
            shown = ShownMonth(app);
            AutomationElement? day = FindDay(app, date) ?? (shown == wanted ? FindDayNumber(app, date) : null);

            if (day != null)
            {
                app.Click(day);
                Thread.Sleep(500);
                return;
            }

            // The calendar opens at the picker's current date, which can be after the one
            // wanted, so the header's month decides the direction.
            if (shown == wanted)
                break;

            string buttonId = shown != null && shown.Value > wanted ? "PreviousButton" : "NextButton";
            AutomationElement? button = app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(buttonId)));

            if (button == null)
                break;

            app.Click(button);
            Thread.Sleep(400);
        }

        throw new Running.StepFailedException($"The date picker '{pickerId}' did not offer {date:d MMM yyyy}; it showed {shown:MMMM yyyy} with {ShownNames(app)}.");
    }

    /// <summary>
    /// The day by its number alone, for calendars that name days that way. The grid also
    /// shows the end of the month before (23 and up, at the top) and the start of the month
    /// after (14 and below, at the bottom), so a low number is the first match and a high
    /// one the last.
    /// </summary>
    private static AutomationElement? FindDayNumber(BastionApp app, DateTime date)
    {
        string day = date.Day.ToString(CultureInfo.InvariantCulture);
        return app.FindInAnyWindow(window =>
        {
            List<AutomationElement> matches = window.FindAllDescendants(condition => condition.ByControlType(ControlType.DataItem).Or(condition.ByControlType(ControlType.Button)).Or(condition.ByControlType(ControlType.ListItem)).Or(condition.ByControlType(ControlType.Custom))).Where(element => string.Equals(Clean(element.Properties.Name.ValueOrDefault), day, StringComparison.Ordinal)).ToList();

            if (matches.Count == 0)
                return null;

            return date.Day <= LastLowDay ? matches[0] : matches[^1];
        });
    }

    /// <summary>
    /// The month the open calendar shows, read from its header button ("February 2029").
    /// </summary>
    private static DateTime? ShownMonth(BastionApp app)
    {
        AutomationElement? header = app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId("HeaderButton")));

        if (DateTime.TryParseExact(Clean(header?.Properties.Name.ValueOrDefault), "MMMM yyyy", CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime month))
            return month;

        return null;
    }

    /// <summary>
    /// The first names in the open calendar, with their kinds, for the failure message.
    /// </summary>
    private static string ShownNames(BastionApp app)
    {
        AutomationElement? header = app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId("HeaderButton")));
        AutomationElement? calendar = header;

        for (int level = 0; calendar != null && level < MaxCalendarDepth && calendar.Properties.ControlType.ValueOrDefault != ControlType.Calendar; level++)
            calendar = calendar.Parent;

        if (calendar == null)
            return "no calendar";

        IEnumerable<string> names = calendar.FindAllDescendants().Where(element => Clean(element.Properties.Name.ValueOrDefault).Length > 0).Take(MaxShownNames).Select(element => $"{element.Properties.ControlType.ValueOrDefault}:{Clean(element.Properties.Name.ValueOrDefault)}");
        return string.Join(", ", names);
    }

    private static string Clean(string? name)
    {
        return (name ?? string.Empty).Replace("\u200e", string.Empty, StringComparison.Ordinal).Replace("\u200f", string.Empty, StringComparison.Ordinal).Trim();
    }

    private static AutomationElement? FindDay(BastionApp app, DateTime date)
    {
        string day = date.Day.ToString(CultureInfo.InvariantCulture);
        string month = date.ToString("MMMM", CultureInfo.CurrentCulture);
        string year = date.Year.ToString(CultureInfo.InvariantCulture);
        return app.FindInAnyWindow(window => window.FindAllDescendants(condition => condition.ByControlType(ControlType.DataItem).Or(condition.ByControlType(ControlType.Button)).Or(condition.ByControlType(ControlType.ListItem))).FirstOrDefault(element => Matches(element, day, month, year)));
    }

    private static bool Matches(AutomationElement element, string day, string month, string year)
    {
        string name = (element.Properties.Name.ValueOrDefault ?? string.Empty).Replace("\u200e", string.Empty, StringComparison.Ordinal).Replace("\u200f", string.Empty, StringComparison.Ordinal);

        if (!name.Contains(month, StringComparison.OrdinalIgnoreCase) || !name.Contains(year, StringComparison.Ordinal))
            return false;

        return name.Split([' ', ',', '.'], StringSplitOptions.RemoveEmptyEntries).Contains(day, StringComparer.Ordinal);
    }
    #endregion
}
