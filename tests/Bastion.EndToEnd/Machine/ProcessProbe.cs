using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Reads what a game session changes on another program, with query rights only: its
/// priority, whether Windows runs it in efficiency mode (EcoQoS) and the processor sets it
/// is kept on. Also tells whether this PC has efficiency cores at all.
/// </summary>
public static class ProcessProbe
{
    #region Constants
    private const uint QueryLimitedInformation = 0x1000;
    private const int ProcessPowerThrottling = 4;
    private const uint PowerThrottlingCurrentVersion = 1;
    private const uint ExecutionSpeed = 0x1;
    private const int CpuSetInformation = 0;
    #endregion

    #region Static Methods
    public static bool Exists(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static ProcessPriorityClass Priority(int processId)
    {
        using Process process = Process.GetProcessById(processId);
        return process.PriorityClass;
    }

    /// <summary>
    /// True when the program runs in efficiency mode: execution speed throttling is set and on.
    /// </summary>
    public static bool IsThrottled(int processId)
    {
        using SafeProcessHandle handle = Open(processId);
        PowerThrottlingState state = new PowerThrottlingState { Version = PowerThrottlingCurrentVersion };
        if (!GetProcessInformation(handle, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<PowerThrottlingState>()))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return (state.ControlMask & ExecutionSpeed) != 0 && (state.StateMask & ExecutionSpeed) != 0;
    }

    /// <summary>
    /// The processor sets the program is kept on; empty when it may run on any.
    /// </summary>
    public static IReadOnlyList<uint> CpuSets(int processId)
    {
        using SafeProcessHandle handle = Open(processId);
        GetProcessDefaultCpuSets(handle, null, 0, out uint needed);
        if (needed == 0)
            return [];

        uint[] ids = new uint[needed];
        if (!GetProcessDefaultCpuSets(handle, ids, needed, out needed))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return ids.Take((int)needed).ToList();
    }

    /// <summary>
    /// The processor sets of the efficiency cores: those of the lowest efficiency class, when
    /// the processor has more than one class. Empty on a PC with one kind of core.
    /// </summary>
    public static IReadOnlyList<uint> EfficiencyCpuSets()
    {
        GetSystemCpuSetInformation(IntPtr.Zero, 0, out uint length, IntPtr.Zero, 0);
        if (length == 0)
            return [];

        IntPtr buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetSystemCpuSetInformation(buffer, length, out length, IntPtr.Zero, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            List<(uint Id, byte Class)> sets = [];
            int offset = 0;
            while (offset < length)
            {
                int size = Marshal.ReadInt32(buffer, offset);
                int type = Marshal.ReadInt32(buffer, offset + 4);
                if (type == CpuSetInformation)
                    sets.Add(((uint)Marshal.ReadInt32(buffer, offset + 8), Marshal.ReadByte(buffer, offset + 18)));
                offset += size;
            }

            if (sets.Select(set => set.Class).Distinct().Count() < 2)
                return [];
            byte lowest = sets.Min(set => set.Class);
            return sets.Where(set => set.Class == lowest).Select(set => set.Id).ToList();
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static SafeProcessHandle Open(int processId)
    {
        SafeProcessHandle handle = OpenProcess(QueryLimitedInformation, false, (uint)processId);
        if (handle.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return handle;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessInformation(SafeProcessHandle process, int informationClass, ref PowerThrottlingState information, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessDefaultCpuSets(SafeProcessHandle process, uint[]? cpuSetIds, uint count, out uint required);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemCpuSetInformation(IntPtr information, uint length, out uint returned, IntPtr process, uint flags);
    #endregion

    #region Nested Types
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }
    #endregion
}
