using Bastion.Core.Enums;
using Bastion.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One built-in Windows app: its size, whether it came back after an update, the
/// recommendation, the tick for Remove selected and the Remove or Restore button.
/// </summary>
public sealed partial class BuiltInAppRowViewModel : ObservableObject
{
    #region Fields
    private readonly Func<BuiltInAppRowViewModel, Task> remove;
    private readonly Func<BuiltInAppRowViewModel, Task> restore;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
    #endregion

    #region Properties
    public BuiltInAppState State { get; }

    public string PackageName { get; }

    public string Name { get; }

    public string Publisher { get; }

    public string DetailText { get; }

    public string StateText { get; }

    public Recommendation Recommendation { get; }

    public string BadgeText { get; }

    public string ReasonText { get; }

    public bool IsCameBack
    {
        get
        {
            return State.Status == BuiltInAppStatus.CameBack;
        }
    }
    #endregion

    public BuiltInAppRowViewModel(BuiltInAppState state, string publisher, string detailText, string stateText, Recommendation recommendation, string badgeText, string reasonText, Func<BuiltInAppRowViewModel, Task> remove, Func<BuiltInAppRowViewModel, Task> restore)
    {
        State = state;
        PackageName = state.Definition.PackageName;
        Name = state.Definition.Name;
        Publisher = publisher;
        DetailText = detailText;
        StateText = stateText;
        Recommendation = recommendation;
        BadgeText = badgeText;
        ReasonText = reasonText;
        this.remove = remove;
        this.restore = restore;
    }

    #region Private Methods
    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task RemoveAsync()
    {
        return remove(this);
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task RestoreAsync()
    {
        return restore(this);
    }

    private bool CanAct()
    {
        return !IsBusy;
    }
    #endregion
}
