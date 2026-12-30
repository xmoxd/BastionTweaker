namespace Bastion.Core.Interfaces;

/// <summary>
/// Tells whether a program is running, by its process name, such as "msedge".
/// </summary>
public interface IRunningProcesses
{
    /// <summary>
    /// True when at least one process with this name is running.
    /// </summary>
    public bool IsRunning(string processName);
}
