namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One charge on the "Next 30 days" timeline.
/// </summary>
public sealed class TimelineEntryViewModel
{
    #region Properties
    public Guid Id { get; }

    public string DateText { get; }

    public string Name { get; }

    public string AmountText { get; }

    public bool IsFirstCharge { get; }

    public int ColorIndex { get; }
    #endregion

    public TimelineEntryViewModel(Guid id, string dateText, string name, string amountText, bool isFirstCharge, int colorIndex)
    {
        Id = id;
        DateText = dateText;
        Name = name;
        AmountText = amountText;
        IsFirstCharge = isFirstCharge;
        ColorIndex = colorIndex;
    }
}
