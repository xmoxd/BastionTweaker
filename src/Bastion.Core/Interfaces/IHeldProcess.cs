using Bastion.Core.Enums;

namespace Bastion.Core.Interfaces;

/// <summary>
/// A process holding a file, opened when it was listed. The open handle keeps Windows from
/// giving its number to another process, and every action goes through it after checking
/// that the image path and start time still match.
/// </summary>
public interface IHeldProcess : IDisposable
{
    public int ProcessId { get; }

    public string Name { get; }

    public string? ImagePath { get; }

    public DateTimeOffset StartTime { get; }

    public HolderKind Kind { get; }

    /// <summary>
    /// The service's short name, for a service.
    /// </summary>
    public string? ServiceName { get; }

    /// <summary>
    /// False when Bastion could not open the process, so nothing can be done to it.
    /// </summary>
    public bool CanAct { get; }

    /// <summary>
    /// True when Windows marks the process critical: ending it stops Windows.
    /// </summary>
    public bool IsCritical { get; }

    /// <summary>
    /// The process is still running with the same image path and start time.
    /// </summary>
    public bool IsSameProcess();

    /// <summary>
    /// Asks the app's windows to close, the way the close button does. Returns false when
    /// it has no window to ask.
    /// </summary>
    public bool RequestClose();

    /// <summary>
    /// Waits briefly for the process to exit; true when it has.
    /// </summary>
    public Task<bool> WaitForExitAsync(TimeSpan timeout, CancellationToken cancellationToken);

    public void Terminate();
}
