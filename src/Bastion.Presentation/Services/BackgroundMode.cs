using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Enums;

namespace Bastion.Presentation.Services;

/// <summary>
/// Running in the notification area. Closing the window hides it while Keep running in the
/// notification area is on; Quit Bastion, the setup program's close request and the
/// setting turned off quit instead. The first time the window hides, the person is told
/// once that Bastion is still running and how to quit it.
/// </summary>
public sealed class BackgroundMode
{
    #region Fields
    private readonly ISettingsStore settingsStore;
    private readonly bool isAvailable;
    #endregion

    #region Properties
    /// <summary>
    /// Set by Quit Bastion and the close request: the next close quits whatever the setting.
    /// </summary>
    public bool IsQuitting { get; private set; }

    /// <summary>
    /// False in sample data mode, where closing the window always quits, so the sample
    /// files are cleaned up and nothing keeps running.
    /// </summary>
    public bool IsAvailable
    {
        get
        {
            return isAvailable;
        }
    }
    #endregion

    public BackgroundMode(ISettingsStore settingsStore, bool isAvailable)
    {
        this.settingsStore = settingsStore;
        this.isAvailable = isAvailable;
    }

    #region Public Methods
    public void Quit()
    {
        IsQuitting = true;
    }

    public WindowCloseAction Decide()
    {
        if (IsQuitting || !isAvailable || !settingsStore.Load().KeepRunningInBackground)
            return WindowCloseAction.Quit;

        return WindowCloseAction.Hide;
    }

    public bool LocksVaultWhenHidden()
    {
        return settingsStore.Load().LockVaultWhenHidden;
    }

    /// <summary>
    /// True only the first time it is asked, so the notice that Bastion is still running
    /// shows once. Saved before it shows, so a notice that fails is not tried each close.
    /// </summary>
    public bool TakeFirstHideNotice()
    {
        AppSettings settings = settingsStore.Load();

        if (settings.BackgroundNoticeShown)
            return false;

        try
        {
            settingsStore.Save(settings with { BackgroundNoticeShown = true });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        return true;
    }
    #endregion
}
