using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Bastion.Windows.Processes;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Shell;

namespace Bastion.Windows.UserFiles;

/// <summary>
/// Runs work while acting as the person signed in to the desktop. Their rights are taken
/// from the Windows shell's token, as the rest of Bastion does, copied as an
/// impersonation token, and used for the length of one piece of work, so a file the
/// vault or the subscriptions page touches is opened, created and deleted with that
/// person's own rights and never Bastion's administrator rights.
/// </summary>
public sealed class DesktopUserRights : IDesktopUserRights
{
    #region Public Methods
    public T Run<T>(Func<T> work)
    {
        using SafeAccessTokenHandle token = OpenImpersonationToken();
        return WindowsIdentity.RunImpersonated(token, work);
    }

    public void Run(Action work)
    {
        using SafeAccessTokenHandle token = OpenImpersonationToken();
        WindowsIdentity.RunImpersonated(token, work);
    }

    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        using SafeAccessTokenHandle token = OpenImpersonationToken();
        return await WindowsIdentity.RunImpersonatedAsync(token, work);
    }

    public unsafe string KnownFolder(Guid folderId)
    {
        using SafeAccessTokenHandle token = OpenImpersonationToken();
        using SafeFileHandle tokenHandle = new SafeFileHandle(token.DangerousGetHandle(), false);
        HRESULT result = PInvoke.SHGetKnownFolderPath(folderId, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, tokenHandle, out CoTaskMemFreePWSTRSafeHandle path);

        using (path)
        {
            if (result.Failed || path.IsInvalid)
                throw new UserRightsUnavailableException($"Windows did not say where your folder {folderId} is.", Marshal.GetExceptionForHR(result.Value) ?? new InvalidOperationException());

            return new string((char*)path.DangerousGetHandle());
        }
    }
    #endregion

    #region Static Methods
    private static unsafe SafeAccessTokenHandle OpenImpersonationToken()
    {
        HWND shellWindow = PInvoke.GetShellWindow();

        if (shellWindow.IsNull)
            throw new UserRightsUnavailableException("There is no Windows shell to take your own rights from.");

        uint processId;

        if (PInvoke.GetWindowThreadProcessId(shellWindow, &processId) == 0 || processId == 0)
            throw new UserRightsUnavailableException("The Windows shell's process could not be found.");

        using SafeFileHandle shellProcess = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);

        if (shellProcess.IsInvalid)
            throw new UserRightsUnavailableException("The Windows shell's process could not be opened.", new Win32Exception(Marshal.GetLastWin32Error()));

        if (!PInvoke.OpenProcessToken(shellProcess, TOKEN_ACCESS_MASK.TOKEN_DUPLICATE | TOKEN_ACCESS_MASK.TOKEN_QUERY, out SafeFileHandle shellToken))
            throw new UserRightsUnavailableException("The Windows shell's rights could not be read.", new Win32Exception(Marshal.GetLastWin32Error()));

        using (shellToken)
        {
            const TOKEN_ACCESS_MASK access = TOKEN_ACCESS_MASK.TOKEN_QUERY | TOKEN_ACCESS_MASK.TOKEN_IMPERSONATE | TOKEN_ACCESS_MASK.TOKEN_DUPLICATE;

            if (!PInvoke.DuplicateTokenEx(shellToken, access, null, SECURITY_IMPERSONATION_LEVEL.SecurityImpersonation, TOKEN_TYPE.TokenImpersonation, out SafeFileHandle copy))
                throw new UserRightsUnavailableException("A copy of your own rights could not be made.", new Win32Exception(Marshal.GetLastWin32Error()));

            SafeAccessTokenHandle token = new SafeAccessTokenHandle(copy.DangerousGetHandle());
            copy.SetHandleAsInvalid();
            return token;
        }
    }
    #endregion
}
