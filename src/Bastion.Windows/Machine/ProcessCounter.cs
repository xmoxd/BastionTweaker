using System.Diagnostics;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Machine;

/// <summary>
/// Counts running processes with <see cref="Process.GetProcesses()"/>.
/// </summary>
public sealed class ProcessCounter : IProcessCounter
{
    #region Public Methods
    public int CountProcesses()
    {
        Process[] processes = Process.GetProcesses();
        int count = processes.Length;

        foreach (Process process in processes)
        {
            process.Dispose();
        }

        return count;
    }
    #endregion
}
