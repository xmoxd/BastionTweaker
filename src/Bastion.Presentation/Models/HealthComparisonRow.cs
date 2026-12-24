namespace Bastion.Presentation.Models;

/// <summary>
/// One row of the Health page's before-and-after table.
/// </summary>
public sealed record HealthComparisonRow(string Title, string FirstText, string LatestText, string ChangeText, bool IsBetter)
{
    #region Properties
    public bool IsNeutral
    {
        get
        {
            return !IsBetter;
        }
    }
    #endregion
}
