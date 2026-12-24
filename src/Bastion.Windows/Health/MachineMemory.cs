using System.ComponentModel;
using System.Runtime.InteropServices;
using Bastion.Core.Interfaces;
using Bastion.Windows.Secrets;
using Windows.Win32;
using Windows.Win32.System.SystemInformation;

namespace Bastion.Windows.Health;

/// <summary>
/// Reads physical memory from GlobalMemoryStatusEx and the time since the last keyboard or
/// mouse input from the session's own input clock.
/// </summary>
public sealed unsafe class MachineMemory : IMachineMemory
{
    #region Properties
    public long TotalBytes
    {
        get
        {
            return (long)Read().ullTotalPhys;
        }
    }

    public long InUseBytes
    {
        get
        {
            MEMORYSTATUSEX status = Read();
            return (long)(status.ullTotalPhys - status.ullAvailPhys);
        }
    }

    public TimeSpan SinceLastInput
    {
        get
        {
            return IdleClock.SinceLastInput();
        }
    }
    #endregion

    #region Static Methods
    private static MEMORYSTATUSEX Read()
    {
        MEMORYSTATUSEX status = new MEMORYSTATUSEX { dwLength = (uint)sizeof(MEMORYSTATUSEX) };
        if (!PInvoke.GlobalMemoryStatusEx(ref status))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return status;
    }
    #endregion
}
