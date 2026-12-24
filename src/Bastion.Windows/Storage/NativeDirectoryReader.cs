using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Bastion.Windows.Storage;

/// <summary>
/// Lists a folder with GetFileInformationByHandleEx and the full directory information
/// class, which returns every entry's length, allocated size, attributes and reparse tag
/// in large batches. The folder is opened with FILE_FLAG_OPEN_REPARSE_POINT, so a link
/// is never followed even when one is opened directly.
/// </summary>
internal static unsafe class NativeDirectoryReader
{
    #region Constants
    private const string ExtendedPathPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";
    private const string UncPrefix = @"\\";
    private const string CurrentFolderName = ".";
    private const string ParentFolderName = "..";
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads every entry of the folder into the list, skipping "." and "..". Returns zero
    /// on success or the Win32 error code. On an error part way through, the entries read
    /// before it stay in the list.
    /// </summary>
    public static int ReadEntries(string folderPath, List<NativeDirectoryEntry> entries, byte[] buffer)
    {
        entries.Clear();

        using SafeFileHandle handle = PInvoke.CreateFile(ToExtendedPath(folderPath), (uint)FILE_ACCESS_RIGHTS.FILE_LIST_DIRECTORY, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT, null);

        if (handle.IsInvalid)
            return Marshal.GetLastWin32Error();

        return ReadEntries(handle, entries, buffer);
    }

    /// <summary>
    /// Reads every entry of a folder that is already open with FILE_LIST_DIRECTORY access,
    /// so the listing comes from exactly the folder the handle refers to.
    /// </summary>
    public static int ReadEntries(SafeFileHandle handle, List<NativeDirectoryEntry> entries, byte[] buffer)
    {
        entries.Clear();

        // The caller keeps the SafeFileHandle open for the duration of this call, so the
        // raw handle is valid for every call below.
        HANDLE rawHandle = (HANDLE)handle.DangerousGetHandle();
        FILE_INFO_BY_HANDLE_CLASS informationClass = FILE_INFO_BY_HANDLE_CLASS.FileFullDirectoryRestartInfo;

        fixed (byte* bufferPointer = buffer)
        {
            while (true)
            {
                if (!PInvoke.GetFileInformationByHandleEx(rawHandle, informationClass, bufferPointer, (uint)buffer.Length))
                {
                    int error = Marshal.GetLastWin32Error();
                    return error == (int)WIN32_ERROR.ERROR_NO_MORE_FILES ? 0 : error;
                }

                informationClass = FILE_INFO_BY_HANDLE_CLASS.FileFullDirectoryInfo;
                AddEntries(bufferPointer, entries);
            }
        }
    }

    /// <summary>
    /// Prefixes the path with \\?\ so paths longer than MAX_PATH can be opened.
    /// </summary>
    public static string ToExtendedPath(string path)
    {
        if (path.StartsWith(ExtendedPathPrefix, StringComparison.Ordinal))
            return path;

        if (path.StartsWith(UncPrefix, StringComparison.Ordinal))
            return string.Concat(ExtendedUncPrefix, path.AsSpan(UncPrefix.Length));

        return ExtendedPathPrefix + path;
    }

    private static void AddEntries(byte* bufferPointer, List<NativeDirectoryEntry> entries)
    {
        byte* entryPointer = bufferPointer;

        while (true)
        {
            FILE_FULL_DIR_INFO* information = (FILE_FULL_DIR_INFO*)entryPointer;
            string name = new string((char*)&information->FileName, 0, (int)(information->FileNameLength / sizeof(char)));

            if (!string.Equals(name, CurrentFolderName, StringComparison.Ordinal) && !string.Equals(name, ParentFolderName, StringComparison.Ordinal))
            {
                FileAttributes attributes = (FileAttributes)information->FileAttributes;
                uint reparseTag = (attributes & FileAttributes.ReparsePoint) != 0 ? information->EaSize : 0;
                entries.Add(new NativeDirectoryEntry(name, attributes, information->EndOfFile, information->AllocationSize, information->CreationTime, information->LastWriteTime, reparseTag));
            }

            if (information->NextEntryOffset == 0)
                return;

            entryPointer += information->NextEntryOffset;
        }
    }
    #endregion
}
