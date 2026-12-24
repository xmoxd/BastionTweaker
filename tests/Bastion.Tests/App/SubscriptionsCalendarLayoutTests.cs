using System.Globalization;
using System.Text.RegularExpressions;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.App;

/// <summary>
/// The month grid wraps its days by width, so a day wider than a seventh of the narrowest
/// calendar would push Sunday onto the next row and put every later day under the wrong
/// weekday.
/// </summary>
public sealed partial class SubscriptionsCalendarLayoutTests
{
    #region Constants
    private const int DaysInWeek = 7;
    private const double NarrowestCalendar = 300;
    #endregion

    [Fact]
    public void SevenDaysFitInTheNarrowestCalendar()
    {
        string xaml = File.ReadAllText(Path.Join(ResourceFileStrings.FindRepositoryRoot(), "src", "Bastion.App", "Views", "SubscriptionsPage.xaml"));
        Match layout = CalendarLayout().Match(xaml);

        Assert.True(layout.Success, "The month grid's UniformGridLayout was not found.");
        Assert.Equal(DaysInWeek.ToString(CultureInfo.InvariantCulture), layout.Groups["columns"].Value);
        Assert.True(double.Parse(layout.Groups["width"].Value, CultureInfo.InvariantCulture) * DaysInWeek <= NarrowestCalendar);
    }

    #region Static Methods
    [GeneratedRegex(@"<UniformGridLayout MaximumRowsOrColumns=""(?<columns>\d+)"" MinItemWidth=""(?<width>[\d.]+)""", RegexOptions.None, 1000)]
    private static partial Regex CalendarLayout();
    #endregion
}
