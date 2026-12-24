using Bastion.Core.Enums;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The scheduled tasks that start automatic scans. Each runs the installed agent with
/// highest privileges and a fixed command line; the implementation takes the agent's path
/// only from the installed folder, never from the caller.
/// </summary>
public interface IAutoScanScheduler
{
    public bool IsRegistered(AutoScanTrigger trigger);

    public void Register(AutoScanTrigger trigger);

    public void Remove(AutoScanTrigger trigger);

    /// <summary>
    /// Starts a registered task now, as its trigger would.
    /// </summary>
    public void RunNow(AutoScanTrigger trigger);
}
