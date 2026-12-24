using System.Runtime.InteropServices;
using Bastion.Windows.Processes;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace Bastion.Windows.UserFiles;

/// <summary>
/// Runs work with the rights the process already has. For a program that already runs as
/// the desktop user without administrator rights, and for tests.
/// </summary>
public sealed class CurrentUserRights : IDesktopUserRights
{
    #region Public Methods
    public T Run<T>(Func<T> work)
    {
        return work();
    }

    public void Run(Action work)
    {
        work();
    }

    public Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        return work();
    }

    public unsafe string KnownFolder(Guid folderId)
    {
        HRESULT result = PInvoke.SHGetKnownFolderPath(folderId, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, null, out CoTaskMemFreePWSTRSafeHandle path);

        using (path)
        {
            if (result.Failed || path.IsInvalid)
                throw new UserRightsUnavailableException($"Windows did not say where your folder {folderId} is.", Marshal.GetExceptionForHR(result.Value) ?? new InvalidOperationException());

            return new string((char*)path.DangerousGetHandle());
        }
    }
    #endregion
}
