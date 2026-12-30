namespace Bastion.Core.Interfaces;

/// <summary>
/// Runs one of Windows' own Disk Cleanup handlers, such as Update Cleanup, the way Disk
/// Cleanup does. Bastion never deletes what these handlers own; Windows does.
/// </summary>
public interface IWindowsCleanupRunner
{
    /// <summary>
    /// Runs the handler and waits for it to finish. Cancellation is honoured only before it
    /// starts. Throws <see cref="InvalidOperationException"/> when it cannot run or fails.
    /// </summary>
    public Task RunAsync(string handlerName, CancellationToken cancellationToken);
}
