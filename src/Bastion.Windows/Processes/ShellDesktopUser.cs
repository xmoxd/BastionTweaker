using System.Security.Principal;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Shell;

namespace Bastion.Windows.Processes;

/// <summary>
/// The account signed in to the desktop, read from the token of the Windows shell (the
/// process that owns the desktop window). When another administrator approved Bastion's
/// elevation prompt, Bastion runs as that administrator but this is still the person at
/// the desktop. The answer is kept for the life of the process once found.
///
/// Flow: shell window → its process → its token → the account's SID and name, and its
/// Startup folder through SHGetKnownFolderPath with that token.
/// </summary>
public sealed class ShellDesktopUser : IDesktopUser
{
    #region Fields
    private readonly Lock gate = new Lock();
    private DesktopAccount? account;
    #endregion

    #region Public Methods
    public DesktopAccount? Find()
    {
        lock (gate)
        {
            account ??= TryRead();
            return account;
        }
    }
    #endregion

    #region Static Methods
    private static unsafe DesktopAccount? TryRead()
    {
        HWND shellWindow = PInvoke.GetShellWindow();

        if (shellWindow.IsNull)
            return null;

        uint processId;

        if (PInvoke.GetWindowThreadProcessId(shellWindow, &processId) == 0 || processId == 0)
            return null;

        using SafeFileHandle shellProcess = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);

        if (shellProcess.IsInvalid)
            return null;

        if (!PInvoke.OpenProcessToken(shellProcess, TOKEN_ACCESS_MASK.TOKEN_QUERY | TOKEN_ACCESS_MASK.TOKEN_IMPERSONATE | TOKEN_ACCESS_MASK.TOKEN_DUPLICATE, out SafeFileHandle token))
            return null;

        using (token)
        {
            SecurityIdentifier? sid = ReadSid(token);

            if (sid == null)
                return null;

            string? startup = ReadStartupFolder(token);

            if (startup == null)
                return null;

            return new DesktopAccount(sid.Value, NameOf(sid), startup);
        }
    }

    private static unsafe SecurityIdentifier? ReadSid(SafeFileHandle token)
    {
        PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenUser, null, 0, out uint length);

        if (length == 0)
            return null;

        byte[] buffer = new byte[length];

        fixed (byte* pointer = buffer)
        {
            if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenUser, pointer, length, out uint _))
                return null;

            return new SecurityIdentifier((nint)((TOKEN_USER*)pointer)->User.Sid.Value);
        }
    }

    private static unsafe string? ReadStartupFolder(SafeFileHandle token)
    {
        HRESULT result = PInvoke.SHGetKnownFolderPath(PInvoke.FOLDERID_Startup, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, token, out CoTaskMemFreePWSTRSafeHandle path);

        using (path)
        {
            if (result.Failed || path.IsInvalid)
                return null;

            return new string((char*)path.DangerousGetHandle());
        }
    }

    private static string NameOf(SecurityIdentifier sid)
    {
        try
        {
            return sid.Translate(typeof(NTAccount)).Value;
        }
        catch (IdentityNotMappedException)
        {
            return sid.Value;
        }
        catch (SystemException)
        {
            return sid.Value;
        }
    }
    #endregion
}
