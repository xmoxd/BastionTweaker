namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The payments of one stretch of time, such as Today or November 2026, with their total.
/// </summary>
public sealed class PaymentGroupViewModel
{
    #region Properties
    public string Title { get; }

    public string TotalText { get; }

    public IReadOnlyList<PaymentRowViewModel> Rows { get; }
    #endregion

    public PaymentGroupViewModel(string title, string totalText, IReadOnlyList<PaymentRowViewModel> rows)
    {
        Title = title;
        TotalText = totalText;
        Rows = rows;
    }
}
