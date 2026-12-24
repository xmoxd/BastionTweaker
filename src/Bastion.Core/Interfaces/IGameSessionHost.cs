using Bastion.Core.Services;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Runs game sessions in this program while it holds the one lock all Bastion programs
/// share. Start and stop on the same thread.
/// </summary>
public interface IGameSessionHost
{
    public GameSessionEngine Engine { get; }

    public bool IsRunning { get; }

    /// <summary>
    /// Raised when a session starts, samples or ends, on a background thread.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Takes the lock, repairs an interrupted session and follows the window in front.
    /// Returns false when another Bastion program holds the lock.
    /// </summary>
    public bool StartSessions(bool wait);

    /// <summary>
    /// Ends a running session, putting everything back, and lets the lock go.
    /// </summary>
    public void StopSessions();

    /// <summary>
    /// Repairs an interrupted session without starting to watch, when no other Bastion
    /// program holds the lock. Returns the number of changes put back.
    /// </summary>
    public int? RepairNow();

    public void Refresh();
}
