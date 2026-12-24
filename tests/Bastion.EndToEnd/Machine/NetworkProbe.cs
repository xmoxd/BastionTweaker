using System.Runtime.InteropServices;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// The TCP connections a process has open, read from Windows' own TCP table for IPv4 and
/// IPv6. A listening socket counts too: the vault never needs one.
/// </summary>
public static class NetworkProbe
{
    #region Constants
    private const int Ipv4RowSize = 24;
    private const int Ipv6RowSize = 56;
    private const int Ipv4PidOffset = 20;
    private const int Ipv6PidOffset = 52;
    private const uint InsufficientBuffer = 122;
    #endregion

    #region Static Methods
    public static int ConnectionsOf(int processId)
    {
        return Count(processId, PersonalNativeMethods.InternetV4, Ipv4RowSize, Ipv4PidOffset) + Count(processId, PersonalNativeMethods.InternetV6, Ipv6RowSize, Ipv6PidOffset);
    }

    /// <summary>
    /// The table can grow between asking for its size and reading it, so a short buffer is
    /// asked for again.
    /// </summary>
    private static int Count(int processId, int family, int rowSize, int pidOffset)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            int size = 0;
            _ = PersonalNativeMethods.GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, PersonalNativeMethods.TcpTableOwnerPidAll, 0);
            size += 16 * rowSize;
            IntPtr table = Marshal.AllocHGlobal(size);

            try
            {
                uint result = PersonalNativeMethods.GetExtendedTcpTable(table, ref size, false, family, PersonalNativeMethods.TcpTableOwnerPidAll, 0);

                if (result == InsufficientBuffer)
                    continue;

                if (result != 0)
                    throw new IOException($"Windows did not return its TCP table (error {result}).");

                int rows = Marshal.ReadInt32(table);
                int found = 0;

                for (int row = 0; row < rows; row++)
                {
                    if (Marshal.ReadInt32(table, 4 + (row * rowSize) + pidOffset) == processId)
                        found++;
                }

                return found;
            }
            finally
            {
                Marshal.FreeHGlobal(table);
            }
        }

        throw new IOException("Windows' TCP table kept growing while it was read.");
    }
    #endregion
}
