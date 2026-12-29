using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Running in the background: keep running in the notification area, start when I sign
/// in, and lock the vault when Bastion is hidden. The two below depend on the first, so
/// they are dimmed while it is off. Start when I sign in can be changed only from the
/// installed copy, as automatic scans can.
/// </summary>
public sealed partial class SettingsViewModel
{
    #region Fields
    private readonly ISignInStart signInStart;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeStartAtSignIn))]
    public partial bool KeepRunningInBackground { get; set; }

    [ObservableProperty]
    public partial bool StartAtSignIn { get; set; }

    [ObservableProperty]
    public partial bool LockVaultWhenHidden { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeStartAtSignIn))]
    public partial bool IsStartAtSignInAvailable { get; set; }

    [ObservableProperty]
    public partial string StartAtSignInDetail { get; set; } = string.Empty;
    #endregion

    #region Properties
    public bool CanChangeStartAtSignIn
    {
        get
        {
            return IsStartAtSignInAvailable && KeepRunningInBackground;
        }
    }
    #endregion

    #region Private Methods
    private void ShowBackground(AppSettings settings)
    {
        KeepRunningInBackground = settings.KeepRunningInBackground;
        LockVaultWhenHidden = settings.LockVaultWhenHidden;
        IsStartAtSignInAvailable = signInStart.CanChange();
        StartAtSignIn = IsStartAtSignInAvailable && signInStart.IsOn();
        StartAtSignInDetail = formatter.GetString(IsStartAtSignInAvailable ? StringKeys.SettingsStartAtSignInDetail : StringKeys.SettingsStartAtSignInNeedsInstall);
    }

    /// <summary>
    /// Turns the sign-in task on or off. A failure puts the switch back as the task is,
    /// with a message.
    /// </summary>
    private void ApplyStartAtSignIn(bool on)
    {
        try
        {
            if (on)
                signInStart.TurnOn();
            else
                signInStart.TurnOff();

            MessageText = string.Empty;
        }
        catch (InvalidOperationException)
        {
            MessageText = formatter.GetString(StringKeys.SettingsStartAtSignInFailed);
            isLoading = true;
            StartAtSignIn = signInStart.IsOn();
            isLoading = false;
        }
    }
    #endregion

    #region Partial Methods
    partial void OnKeepRunningInBackgroundChanged(bool value)
    {
        if (isLoading)
            return;

        AppSettings settings = settingsStore.Load() with { KeepRunningInBackground = value };

        if (!TrySave(() => settingsStore.Save(settings)))
            return;

        // Nothing opens Bastion in the background once it no longer stays there.
        if (!value && StartAtSignIn)
            StartAtSignIn = false;
    }

    partial void OnStartAtSignInChanged(bool value)
    {
        if (isLoading)
            return;

        ApplyStartAtSignIn(value);
    }

    partial void OnLockVaultWhenHiddenChanged(bool value)
    {
        if (isLoading)
            return;

        AppSettings settings = settingsStore.Load() with { LockVaultWhenHidden = value };
        TrySave(() => settingsStore.Save(settings));
    }
    #endregion
}
