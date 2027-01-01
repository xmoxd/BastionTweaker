using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Date arithmetic for billing cycles. Months and years keep the subscription's anchor
/// day: a charge on 31 January falls on 28 February (29 in a leap year), then 31 March. A
/// yearly charge on 29 February falls on 28 February in other years and returns to the
/// 29th in the next leap year.
/// </summary>
public static class CycleCalculator
{
    #region Constants
    private const int MaximumSteps = 10_000;
    #endregion

    #region Static Methods
    public static DateOnly Next(DateOnly current, BillingCycle cycle, int anchorDay)
    {
        return cycle.Unit switch
        {
            CycleUnit.Day => current.AddDays(cycle.Every),
            CycleUnit.Week => current.AddDays(7 * cycle.Every),
            CycleUnit.Month => AddMonthsKeepingDay(current, cycle.Every, anchorDay),
            _ => AddMonthsKeepingDay(current, 12 * cycle.Every, anchorDay)
        };
    }

    /// <summary>
    /// The due date one cycle before, keeping the anchor day as <see cref="Next"/> does.
    /// </summary>
    public static DateOnly Previous(DateOnly current, BillingCycle cycle, int anchorDay)
    {
        return cycle.Unit switch
        {
            CycleUnit.Day => current.AddDays(-cycle.Every),
            CycleUnit.Week => current.AddDays(-7 * cycle.Every),
            CycleUnit.Month => AddMonthsKeepingDay(current, -cycle.Every, anchorDay),
            _ => AddMonthsKeepingDay(current, -12 * cycle.Every, anchorDay)
        };
    }

    /// <summary>
    /// The first due date on or after <paramref name="day"/>, stepping from
    /// <paramref name="current"/>.
    /// </summary>
    public static DateOnly FirstOnOrAfter(DateOnly current, BillingCycle cycle, int anchorDay, DateOnly day)
    {
        DateOnly due = current;

        for (int step = 0; due < day && step < MaximumSteps; step++)
            due = Next(due, cycle, anchorDay);

        return due;
    }

    /// <summary>
    /// How many charges a cycle makes in an average year.
    /// </summary>
    public static decimal ChargesPerYear(BillingCycle cycle)
    {
        return cycle.Unit switch
        {
            CycleUnit.Day => 365.2425m / cycle.Every,
            CycleUnit.Week => 365.2425m / 7m / cycle.Every,
            CycleUnit.Month => 12m / cycle.Every,
            _ => 1m / cycle.Every
        };
    }

    private static DateOnly AddMonthsKeepingDay(DateOnly current, int months, int anchorDay)
    {
        DateOnly moved = current.AddMonths(months);
        int day = Math.Min(Math.Clamp(anchorDay, 1, 31), DateTime.DaysInMonth(moved.Year, moved.Month));
        return new DateOnly(moved.Year, moved.Month, day);
    }
    #endregion
}
