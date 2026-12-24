using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A group of services that belong together, such as one app's services, with buttons
/// that start or stop all of them.
/// </summary>
public sealed partial class ServiceGroupViewModel : ObservableObject
{
    #region Fields
    private readonly Func<ServiceGroupViewModel, bool, Task> startOrStopAll;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartAllCommand), nameof(StopAllCommand))]
    public partial bool IsBusy { get; set; }
    #endregion

    #region Properties
    public string Name { get; }

    public List<ServiceRowViewModel> Rows { get; } = [];
    #endregion

    public ServiceGroupViewModel(string name, Func<ServiceGroupViewModel, bool, Task> startOrStopAll)
    {
        Name = name;
        this.startOrStopAll = startOrStopAll;
    }

    #region Private Methods
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task StartAllAsync()
    {
        return startOrStopAll(this, true);
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task StopAllAsync()
    {
        return startOrStopAll(this, false);
    }

    private bool IsIdle()
    {
        return !IsBusy;
    }
    #endregion
}
