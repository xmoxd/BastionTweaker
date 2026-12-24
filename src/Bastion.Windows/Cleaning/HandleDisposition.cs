using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Deletes an entry through a handle already open on it with delete access, so what was
/// checked through that handle is exactly what goes.
/// </summary>
public static unsafe class HandleDisposition
{
    #region Static Methods
    /// <summary>
    /// Marks the entry for deletion through its handle and returns 0, or the Windows error.
    /// POSIX semantics remove the name at once even while another program holds the file
    /// open with delete sharing; file systems without them fall back to the classic
    /// disposition, applied when the handle closes.
    /// </summary>
    public static int Delete(SafeFileHandle handle)
    {
        FILE_DISPOSITION_INFO_EX extended = new FILE_DISPOSITION_INFO_EX
        {
            Flags = FILE_DISPOSITION_INFO_EX_FLAGS.FILE_DISPOSITION_FLAG_DELETE | FILE_DISPOSITION_INFO_EX_FLAGS.FILE_DISPOSITION_FLAG_POSIX_SEMANTICS | FILE_DISPOSITION_INFO_EX_FLAGS.FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE
        };

        if (PInvoke.SetFileInformationByHandle((HANDLE)handle.DangerousGetHandle(), FILE_INFO_BY_HANDLE_CLASS.FileDispositionInfoEx, &extended, (uint)sizeof(FILE_DISPOSITION_INFO_EX)))
            return 0;

        int error = Marshal.GetLastWin32Error();

        if (error == (int)WIN32_ERROR.ERROR_INVALID_PARAMETER || error == (int)WIN32_ERROR.ERROR_NOT_SUPPORTED || error == (int)WIN32_ERROR.ERROR_INVALID_FUNCTION)
        {
            FILE_DISPOSITION_INFO classic = new FILE_DISPOSITION_INFO { DeleteFile = true };

            if (PInvoke.SetFileInformationByHandle((HANDLE)handle.DangerousGetHandle(), FILE_INFO_BY_HANDLE_CLASS.FileDispositionInfo, &classic, (uint)sizeof(FILE_DISPOSITION_INFO)))
                return 0;

            error = Marshal.GetLastWin32Error();
        }

        return error;
    }
    #endregion
}
