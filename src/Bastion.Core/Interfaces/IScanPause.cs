namespace Bastion.Core.Interfaces;

/// <summary>
/// Tells automatic scans that a game session has paused them, and waits for it to end.
/// </summary>
public interface IScanPause
{
    public bool IsPaused();

    /// <summary>
    /// Waits until no session pauses scans, or until the limit passes. Returns true when
    /// scans may run.
    /// </summary>
    public Task<bool> WaitAsync(TimeSpan limit, CancellationToken cancellationToken);
}
