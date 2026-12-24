using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// How often a subscription charges: every <see cref="Every"/> days, weeks, months or
/// years. Monthly, every 3 months and yearly are the common ones.
/// </summary>
public sealed record BillingCycle(CycleUnit Unit, int Every)
{
    #region Static Fields
    public static readonly BillingCycle Weekly = new BillingCycle(CycleUnit.Week, 1);
    public static readonly BillingCycle Monthly = new BillingCycle(CycleUnit.Month, 1);
    public static readonly BillingCycle Quarterly = new BillingCycle(CycleUnit.Month, 3);
    public static readonly BillingCycle Yearly = new BillingCycle(CycleUnit.Year, 1);
    #endregion

    #region Static Methods
    /// <summary>
    /// The largest <see cref="Every"/> accepted for each unit: ten years of any of them.
    /// </summary>
    public static int MaximumEvery(CycleUnit unit)
    {
        return unit switch
        {
            CycleUnit.Day => 3650,
            CycleUnit.Week => 520,
            CycleUnit.Month => 120,
            _ => 10
        };
    }
    #endregion
}
