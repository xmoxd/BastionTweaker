using Bastion.Vault.Enums;
using Microsoft.Win32;

namespace Bastion.Windows.Secrets;

/// <summary>
/// Reports when Windows locks, goes to sleep or switches to another user, so the vault
/// can lock. Windows sends these to a hidden window that .NET runs on its own thread.
/// </summary>
public sealed class SessionEventsWatcher : IDisposable
{
    #region Fields
    private bool started;
    #endregion

    #region Events
    public event EventHandler<VaultLockReason>? LockNeeded;
    #endregion

    #region Public Methods
    public void Start()
    {
        if (started)
            return;

        // Started from a pool thread so .NET makes its own window thread, whatever the
        // calling thread's message loop is.
        Task.Run(() =>
        {
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }).Wait();

        started = true;
    }

    public void Dispose()
    {
        if (!started)
            return;

        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        started = false;
    }
    #endregion

    #region Event Handlers
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        VaultLockReason? reason = e.Reason switch
        {
            SessionSwitchReason.SessionLock => VaultLockReason.WindowsLocked,
            SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.SessionLogoff => VaultLockReason.UserSwitched,
            _ => null
        };

        if (reason != null)
            LockNeeded?.Invoke(this, reason.Value);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
            LockNeeded?.Invoke(this, VaultLockReason.Sleep);
    }
    #endregion
}
