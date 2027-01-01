namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A charge that does not renew on its own and is due: Bastion asks whether it was paid.
/// </summary>
public sealed class PaymentWaitingViewModel
{
    #region Properties
    public Guid Id { get; }

    public string Name { get; }

    public string Initial { get; }

    public int ColorIndex { get; }

    public string Detail { get; }

    public string ButtonName { get; }
    #endregion

    public PaymentWaitingViewModel(Guid id, string name, string initial, int colorIndex, string detail, string buttonName)
    {
        Id = id;
        Name = name;
        Initial = initial;
        ColorIndex = colorIndex;
        Detail = detail;
        ButtonName = buttonName;
    }
}
