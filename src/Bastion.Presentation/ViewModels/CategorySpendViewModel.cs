namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One bar of "Spending by category": the category, its monthly amount, and the bar's
/// length as a share of the largest category.
/// </summary>
public sealed class CategorySpendViewModel
{
    #region Constants
    private const double BarWidth = 360;
    #endregion

    #region Properties
    public string Name { get; }

    public string AmountText { get; }

    public double Share { get; }

    public int ColorIndex { get; }

    public double BarLength
    {
        get
        {
            return Math.Max(4, Share * BarWidth);
        }
    }
    #endregion

    public CategorySpendViewModel(string name, string amountText, double share, int colorIndex)
    {
        Name = name;
        AmountText = amountText;
        Share = Math.Clamp(share, 0, 1);
        ColorIndex = colorIndex;
    }
}
