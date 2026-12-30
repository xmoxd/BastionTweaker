using System.Diagnostics;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Machine;

/// <summary>
/// Tells whether a program is running with <see cref="Process.GetProcessesByName(string)"/>,
/// counting every session, so a browser another account has open counts as open.
/// </summary>
public sealed class RunningProcesses : IRunningProcesses
{
    #region Public Methods
    public bool IsRunning(string processName)
    {
        Process[] processes = Process.GetProcessesByName(processName);
        bool isRunning = processes.Length > 0;

        foreach (Process process in processes)
        {
            process.Dispose();
        }

        return isRunning;
    }
    #endregion
}
