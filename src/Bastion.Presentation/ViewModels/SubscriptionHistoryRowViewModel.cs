namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One line of a subscription's payment history or price changes.
/// </summary>
public sealed class SubscriptionHistoryRowViewModel
{
    #region Properties
    public string DateText { get; }

    public string Text { get; }

    public string AmountText { get; }

    public bool IsSkipped { get; }
    #endregion

    public SubscriptionHistoryRowViewModel(string dateText, string text, string amountText, bool isSkipped)
    {
        DateText = dateText;
        Text = text;
        AmountText = amountText;
        IsSkipped = isSkipped;
    }
}
