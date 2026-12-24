using Bastion.Vault.Interfaces;

namespace Bastion.Vault.Services;

/// <summary>
/// Copies a secret and clears it again after the chosen time, but only if the clipboard
/// still holds it: if the person copied something else in the meantime, that is left
/// alone. Locking the vault clears a copied secret at once on the same condition.
/// </summary>
public sealed class ClipboardClearer : IDisposable
{
    #region Static Fields
    public static readonly TimeSpan DefaultClearAfter = TimeSpan.FromSeconds(30);
    #endregion

    #region Fields
    private readonly IClipboardAccess clipboard;
    private readonly TimeProvider timeProvider;
    private readonly Lock gate = new Lock();
    private ITimer? timer;
    private uint? copiedSequence;
    #endregion

    public ClipboardClearer(IClipboardAccess clipboard, TimeProvider timeProvider)
    {
        this.clipboard = clipboard;
        this.timeProvider = timeProvider;
    }

    #region Properties
    /// <summary>
    /// True while a copied secret may still be on the clipboard.
    /// </summary>
    public bool IsHoldingSecret
    {
        get
        {
            lock (gate)
                return copiedSequence != null && copiedSequence == clipboard.SequenceNumber();
        }
    }
    #endregion

    #region Public Methods
    public void Copy(string text, TimeSpan clearAfter)
    {
        lock (gate)
        {
            timer?.Dispose();
            clipboard.SetSecret(text);
            uint sequence = clipboard.SequenceNumber();
            copiedSequence = sequence;
            timer = timeProvider.CreateTimer(_ => ClearIfStillOurs(sequence), null, clearAfter, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// Clears now if the clipboard still holds the last secret copied.
    /// </summary>
    public void ClearNow()
    {
        uint? sequence;

        lock (gate)
            sequence = copiedSequence;

        if (sequence != null)
            ClearIfStillOurs(sequence.Value);
    }

    public void Dispose()
    {
        ClearNow();

        lock (gate)
            timer?.Dispose();
    }
    #endregion

    #region Private Methods
    private void ClearIfStillOurs(uint sequence)
    {
        lock (gate)
        {
            if (copiedSequence != sequence)
                return;

            if (clipboard.SequenceNumber() == sequence)
                clipboard.Clear();

            copiedSequence = null;
            timer?.Dispose();
            timer = null;
        }
    }
    #endregion
}
