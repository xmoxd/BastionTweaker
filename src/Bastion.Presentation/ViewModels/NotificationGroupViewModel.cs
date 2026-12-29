namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One day of Notification history: Today, Yesterday or the date.
/// </summary>
public sealed class NotificationGroupViewModel
{
    #region Properties
    public string Header { get; }

    public IReadOnlyList<NotificationRowViewModel> Rows { get; }
    #endregion

    public NotificationGroupViewModel(string header, IReadOnlyList<NotificationRowViewModel> rows)
    {
        Header = header;
        Rows = rows;
    }
}
