using Bastion.Core.Enums;
using Bastion.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One installed app: its icon, size and install date, when it was last used, the
/// recommendation and the Uninstall button.
/// </summary>
public sealed partial class AppRowViewModel : ObservableObject
{
    #region Fields
    private readonly Func<AppRowViewModel, Task> uninstall;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UninstallCommand))]
    public partial bool IsBusy { get; set; }
    #endregion

    #region Properties
    public InstalledApp App { get; }

    public string Name { get; }

    public string Publisher { get; }

    public string DetailText { get; }

    public string LastUsedText { get; }

    public Recommendation Recommendation { get; }

    public string BadgeText { get; }

    public string ReasonText { get; }

    public string? IconPath { get; }
    #endregion

    public AppRowViewModel(InstalledApp app, string publisher, string detailText, string lastUsedText, Recommendation recommendation, string badgeText, string reasonText, Func<AppRowViewModel, Task> uninstall)
    {
        App = app;
        Name = app.Name;
        Publisher = publisher;
        DetailText = detailText;
        LastUsedText = lastUsedText;
        Recommendation = recommendation;
        BadgeText = badgeText;
        ReasonText = reasonText;
        IconPath = app.IconPath;
        this.uninstall = uninstall;
    }

    #region Private Methods
    [RelayCommand(CanExecute = nameof(CanUninstall))]
    private Task UninstallAsync()
    {
        return uninstall(this);
    }

    private bool CanUninstall()
    {
        return !IsBusy;
    }
    #endregion
}
