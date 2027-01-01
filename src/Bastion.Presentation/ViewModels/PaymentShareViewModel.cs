namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One subscription under "Where it went": what it cost in the period, and its bar as a
/// share of the one that cost most.
/// </summary>
public sealed class PaymentShareViewModel
{
    #region Properties
    public Guid Id { get; }

    public string Name { get; }

    public string Initial { get; }

    public int ColorIndex { get; }

    public string AmountText { get; }

    public double Share { get; }
    #endregion

    public PaymentShareViewModel(Guid id, string name, string initial, int colorIndex, string amountText, double share)
    {
        Id = id;
        Name = name;
        Initial = initial;
        ColorIndex = colorIndex;
        AmountText = amountText;
        Share = Math.Clamp(share, 0, 1);
    }
}
