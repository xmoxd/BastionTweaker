using Bastion.Vault.Enums;

namespace Bastion.Presentation.Interfaces;

/// <summary>
/// What the vault needs from Windows and the window: keeping the window out of screen
/// capture, keeping the process out of crash dumps, how long the PC has been idle,
/// where to look for exposed secrets, printing the recovery key, and word that Windows
/// locked, slept or switched user.
/// </summary>
public interface IVaultPlatform
{
    #region Events
    /// <summary>
    /// Raised on the UI thread when Windows locks, sleeps or switches user.
    /// </summary>
    public event EventHandler<VaultLockReason>? LockNeeded;
    #endregion

    #region Public Methods
    public void SetCaptureExcluded(bool excluded);

    public void SetCrashDumpsExcluded(bool excluded);

    public TimeSpan IdleTime();

    public IReadOnlyList<string> ScanRoots();

    public Task<bool> IsHelloAvailableAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Prints the text with Windows' print dialog. Returns false when nothing was printed.
    /// </summary>
    public Task<bool> PrintAsync(string title, string text);
    #endregion
}
