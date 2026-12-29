using Bastion.Core.Models;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One button of a notification card; the first one is the accent button.
/// </summary>
public sealed partial class NotificationButtonViewModel
{
    #region Fields
    private readonly Func<NotificationAction, Task> run;
    #endregion

    #region Properties
    public NotificationAction Action { get; }

    public string Text
    {
        get
        {
            return Action.Text;
        }
    }

    public bool IsPrimary { get; }
    #endregion

    public NotificationButtonViewModel(NotificationAction action, bool isPrimary, Func<NotificationAction, Task> run)
    {
        Action = action;
        IsPrimary = isPrimary;
        this.run = run;
    }

    #region Private Methods
    [RelayCommand]
    private Task RunAsync()
    {
        return run(Action);
    }
    #endregion
}
