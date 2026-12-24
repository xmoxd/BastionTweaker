using Bastion.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One Startup row. Flipping the toggle asks the page to change the entry; when the
/// change does not happen, the toggle goes back without asking again.
/// </summary>
public sealed partial class StartupEntryViewModel : ObservableObject
{
    #region Fields
    private readonly Func<StartupEntryViewModel, bool, Task> changeEnabled;
    private bool isRestoring;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial bool CanToggle { get; set; } = true;
    #endregion

    #region Properties
    public StartupEntry Entry { get; }

    public string Name { get; }

    public string Command { get; }

    public string Publisher { get; }

    public string SourceText { get; }

    public string? ExecutablePath { get; }
    #endregion

    public StartupEntryViewModel(StartupEntry entry, string publisher, string sourceText, Func<StartupEntryViewModel, bool, Task> changeEnabled)
    {
        Entry = entry;
        Name = entry.Name;
        Command = entry.Command;
        Publisher = publisher;
        SourceText = sourceText;
        ExecutablePath = entry.ExecutablePath;
        this.changeEnabled = changeEnabled;
        isRestoring = true;
        IsEnabled = entry.IsEnabled;
        isRestoring = false;
    }

    #region Public Methods
    /// <summary>
    /// Puts the toggle back to the given state without changing the entry.
    /// </summary>
    public void Restore(bool enabled)
    {
        isRestoring = true;
        IsEnabled = enabled;
        isRestoring = false;
    }
    #endregion

    #region Partial Methods
    partial void OnIsEnabledChanged(bool value)
    {
        if (isRestoring)
            return;

        _ = changeEnabled(this, value);
    }
    #endregion
}
