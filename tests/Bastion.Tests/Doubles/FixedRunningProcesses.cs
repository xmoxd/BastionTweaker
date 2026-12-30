using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Reports as running exactly the process names a test lists.
/// </summary>
public sealed class FixedRunningProcesses : IRunningProcesses
{
    #region Properties
    public HashSet<string> Running { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Public Methods
    public bool IsRunning(string processName)
    {
        return Running.Contains(processName);
    }
    #endregion
}
