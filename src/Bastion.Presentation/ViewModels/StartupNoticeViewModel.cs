using Bastion.Presentation.Enums;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One notice at the top of the window: a crash last time, data that was reset, or a part
/// that did not start. Copy details puts the scrubbed details on the clipboard.
/// </summary>
public sealed partial class StartupNoticeViewModel : ObservableObject
{
    #region Fields
    private readonly Action<string> copy;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string Message { get; set; }
    #endregion

    #region Properties
    public StartupNoticeKind Kind { get; }

    public string Key { get; }

    public string Title { get; }

    public string Details { get; }

    public bool HasDetails
    {
        get
        {
            return Details.Length > 0;
        }
    }
    #endregion

    public StartupNoticeViewModel(StartupNoticeKind kind, string key, string title, string message, string details, Action<string> copy)
    {
        Kind = kind;
        Key = key;
        Title = title;
        Message = message;
        Details = details;
        this.copy = copy;
    }

    #region Private Methods
    [RelayCommand]
    private void CopyDetails()
    {
        if (HasDetails)
            copy(Details);
    }
    #endregion
}
