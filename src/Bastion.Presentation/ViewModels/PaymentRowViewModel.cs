using Bastion.Core.Enums;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One payment in the history: what it was for, when, how Bastion knows, and how much.
/// </summary>
public sealed class PaymentRowViewModel
{
    #region Properties
    public Guid Id { get; }

    public string Name { get; }

    public string Initial { get; }

    public int ColorIndex { get; }

    public string DateText { get; }

    public PaymentOrigin Origin { get; }

    public string OriginText { get; }

    public string AmountText { get; }

    /// <summary>
    /// The amount in the home currency, or an empty text when it already is in it.
    /// </summary>
    public string HomeText { get; }
    #endregion

    public PaymentRowViewModel(Guid id, string name, string initial, int colorIndex, string dateText, PaymentOrigin origin, string originText, string amountText, string homeText)
    {
        Id = id;
        Name = name;
        Initial = initial;
        ColorIndex = colorIndex;
        DateText = dateText;
        Origin = origin;
        OriginText = originText;
        AmountText = amountText;
        HomeText = homeText;
    }
}
