using System.ComponentModel;
using System.Runtime.InteropServices;
using Bastion.Core.Interfaces;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;

namespace Bastion.Windows.Security;

/// <summary>
/// Reads the elevation flag of the current process token through Win32.
/// This reflects the token the process actually runs with, so it returns false for
/// an administrator account running without elevation under User Account Control.
/// </summary>
public sealed class ElevationService : IElevationService
{
    #region Public Methods
    /// <summary>
    /// Returns true when the current process token is elevated.
    /// Throws a <see cref="Win32Exception"/> if the token cannot be opened or read.
    /// </summary>
    public bool IsProcessElevated()
    {
        using SafeFileHandle processHandle = PInvoke.GetCurrentProcess_SafeHandle();

        if (!PInvoke.OpenProcessToken(processHandle, TOKEN_ACCESS_MASK.TOKEN_QUERY, out SafeFileHandle tokenHandle))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        using (tokenHandle)
        {
            return ReadTokenElevation(tokenHandle);
        }
    }
    #endregion

    #region Private Methods
    private static unsafe bool ReadTokenElevation(SafeFileHandle tokenHandle)
    {
        TOKEN_ELEVATION elevation = default;
        BOOL succeeded = PInvoke.GetTokenInformation(tokenHandle, TOKEN_INFORMATION_CLASS.TokenElevation, &elevation, (uint)sizeof(TOKEN_ELEVATION), out uint _);

        if (!succeeded)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        return elevation.TokenIsElevated != 0;
    }
    #endregion
}
