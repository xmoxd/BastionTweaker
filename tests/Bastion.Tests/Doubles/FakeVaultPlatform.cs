using Bastion.Presentation.Interfaces;
using Bastion.Vault.Enums;

namespace Bastion.Tests.Doubles;

/// <summary>
/// The window and session around the vault, held in memory: whether capture and crash
/// dumps are excluded, the idle time, what was printed, and Windows locking on request.
/// </summary>
public sealed class FakeVaultPlatform : IVaultPlatform
{
    #region Properties
    public bool CaptureExcluded { get; private set; }

    public bool CrashDumpsExcluded { get; private set; }

    public TimeSpan Idle { get; set; }

    public bool HelloAvailable { get; set; }

    public List<string> Roots { get; } = [];

    public List<(string Title, string Text)> Printed { get; } = [];
    #endregion

    #region Events
    public event EventHandler<VaultLockReason>? LockNeeded;
    #endregion

    #region Public Methods
    public void RaiseLock(VaultLockReason reason)
    {
        LockNeeded?.Invoke(this, reason);
    }

    public void SetCaptureExcluded(bool excluded)
    {
        CaptureExcluded = excluded;
    }

    public void SetCrashDumpsExcluded(bool excluded)
    {
        CrashDumpsExcluded = excluded;
    }

    public TimeSpan IdleTime()
    {
        return Idle;
    }

    public IReadOnlyList<string> ScanRoots()
    {
        return Roots;
    }

    public Task<bool> IsHelloAvailableAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(HelloAvailable);
    }

    public Task<bool> PrintAsync(string title, string text)
    {
        Printed.Add((title, text));
        return Task.FromResult(true);
    }
    #endregion
}
