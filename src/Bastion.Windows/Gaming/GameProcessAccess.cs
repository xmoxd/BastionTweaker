using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.System.Threading;

namespace Bastion.Windows.Gaming;

/// <summary>
/// The only place game sessions open other processes, and the only rights they ask for.
///
/// Reading a program's path, start time and usage asks for limited query access. Changing a
/// background program's priority, efficiency mode and core placement adds the two
/// set-information rights: PROCESS_SET_INFORMATION for priority and efficiency mode, and the
/// narrower PROCESS_SET_LIMITED_INFORMATION that Windows requires for CPU sets. No handle
/// ever carries memory read or write, thread, termination or duplicate-handle rights, and the
/// game is only ever opened for limited query: the session's rules keep it out of every
/// change before a change handle is asked for.
/// </summary>
internal static class GameProcessAccess
{
    #region Constants
    public const PROCESS_ACCESS_RIGHTS QueryRights = PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION;

    public const PROCESS_ACCESS_RIGHTS ChangeRights = PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_ACCESS_RIGHTS.PROCESS_SET_INFORMATION | PROCESS_ACCESS_RIGHTS.PROCESS_SET_LIMITED_INFORMATION;
    #endregion

    #region Static Methods
    /// <summary>
    /// Opens the process to read it, or returns null when it has ended or refuses.
    /// </summary>
    public static SafeFileHandle? OpenToRead(int processId)
    {
        return Open(processId, QueryRights);
    }

    /// <summary>
    /// Opens the process to change its scheduling, or returns null when it has ended or
    /// refuses, such as a protected process.
    /// </summary>
    public static SafeFileHandle? OpenToChange(int processId)
    {
        return Open(processId, ChangeRights);
    }

    private static SafeFileHandle? Open(int processId, PROCESS_ACCESS_RIGHTS rights)
    {
        if (processId <= 0)
            return null;

        SafeFileHandle handle = PInvoke.OpenProcess_SafeHandle(rights, false, (uint)processId);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        return handle;
    }
    #endregion
}
