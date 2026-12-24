namespace Bastion.Core.Interfaces;

/// <summary>
/// Runs Windows' own standard cleanup of the component store. It is never the reset-base
/// cleanup, so installed updates can still be uninstalled afterwards.
/// </summary>
public interface IComponentStoreCleaner
{
    /// <summary>
    /// Starts the cleanup and waits for it to finish. Cancellation is honoured only before
    /// it starts: once running, it is never stopped part way. Throws
    /// <see cref="InvalidOperationException"/> when the cleanup fails.
    /// </summary>
    public Task CleanAsync(CancellationToken cancellationToken);
}
