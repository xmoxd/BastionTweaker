using Bastion.Windows.Storage;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Storage.FileSystem;

namespace Bastion.Windows.Unlock;

/// <summary>
/// The quick answer before any search: tries to open the item the way a delete would, with
/// delete access and no sharing at all, and closes it again at once. If that works, no other
/// program has it open, so nothing is holding it and there is nothing to search for.
///
/// The open never follows a link (it opens the link itself) and never recalls a cloud-only
/// file, so a OneDrive placeholder is not downloaded. Nothing is read, written or changed.
/// A folder counts as free only when the folder and everything inside it, up to
/// <see cref="MostEntries"/> entries, open this way.
/// </summary>
internal static class FreeCheck
{
    #region Constants
    internal const int MostEntries = 1000;
    private const uint DeleteAccess = 0x00010000;
    private const uint ReadAttributesAccess = 0x00000080;
    #endregion

    #region Static Methods
    /// <summary>
    /// True when nothing has the item open; false when something does, or when the answer
    /// could not be had (no rights, too many entries), so the full search runs.
    /// </summary>
    internal static bool IsFree(string path, bool isFolder)
    {
        if (!isFolder)
            return OpensAlone(path, false);

        if (!OpensAlone(path, true))
            return false;

        // Each entry is opened itself; a linked folder is never entered.
        EnumerationOptions options = new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0, IgnoreInaccessible = false };
        Stack<string> folders = new Stack<string>([path]);
        int count = 0;

        try
        {
            while (folders.Count > 0)
            {
                foreach (FileSystemInfo entry in new DirectoryInfo(folders.Pop()).EnumerateFileSystemInfos("*", options))
                {
                    if (++count > MostEntries)
                        return false;

                    bool isLink = entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
                    bool isDirectory = entry.Attributes.HasFlag(FileAttributes.Directory);

                    if (!OpensAlone(entry.FullName, isDirectory))
                        return false;

                    if (isDirectory && !isLink)
                        folders.Push(entry.FullName);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Opens the entry with delete access and no sharing, without following a link and without
    /// recalling a cloud file, and closes it straight away.
    /// </summary>
    internal static bool OpensAlone(string path, bool isFolder)
    {
        FILE_FLAGS_AND_ATTRIBUTES flags = FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_NO_RECALL;

        if (isFolder)
            flags |= FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS;

        using SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(Path.GetFullPath(path)), DeleteAccess | ReadAttributesAccess, 0, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, flags, null);

        // A sharing violation means another program has it open; any other failure means the
        // quick check can't tell, and the full search decides.
        return !handle.IsInvalid;
    }
    #endregion
}
