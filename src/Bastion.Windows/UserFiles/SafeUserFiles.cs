using System.ComponentModel;
using System.Runtime.InteropServices;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Storage;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Bastion.Windows.UserFiles;

/// <summary>
/// File operations that never follow a link. Every open asks Windows for the entry itself
/// rather than what it points to, refuses symbolic links, junctions and mount points, and
/// checks that the opened file's final path lies inside the folder it is meant to be in
/// before anything is read, written or deleted. Other kinds of reparse point (OneDrive
/// placeholders, compressed or deduplicated files) are not links, so they are reopened
/// normally once checked. Call these inside <see cref="IDesktopUserRights.Run{T}"/>.
/// </summary>
public static unsafe class SafeUserFiles
{
    #region Constants
    private const uint ReadData = 0x0001;
    private const uint ReadAttributes = 0x0080;
    private const uint DeleteAccess = 0x00010000;
    private const uint Synchronize = 0x00100000;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint NameSurrogateBit = 0x20000000;
    private const int FileRenameInfoEx = 22;
    private const int FileRenameInfo = 3;
    private const uint RenameReplaceIfExists = 0x1;
    private const uint RenamePosixSemantics = 0x2;
    private const int ListingBufferSize = 64 * 1024;
    #endregion

    #region Static Methods
    /// <summary>
    /// Creates the folder if needed and returns its final path. The folder must resolve to
    /// exactly the path asked for: if it, or any folder above it, is a link the folder is
    /// refused.
    /// </summary>
    public static string EnsureFolder(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        Directory.CreateDirectory(full);
        string resolved = ResolveFolder(full);

        if (!string.Equals(resolved, full, StringComparison.OrdinalIgnoreCase))
            throw new UnsafeFileException($"'{full}' leads to '{resolved}', so Bastion will not use it.");

        return resolved;
    }

    /// <summary>
    /// The final path of an existing folder, refusing it when the folder itself is a link.
    /// </summary>
    public static string ResolveFolder(string path)
    {
        using SafeFileHandle handle = Open(path, ReadAttributes | Synchronize, FILE_CREATION_DISPOSITION.OPEN_EXISTING, true);
        Entry entry = Describe(handle);

        if (entry.IsLink)
            throw new UnsafeFileException($"'{path}' is a link, so Bastion will not use it.");

        if (!entry.IsDirectory)
            throw new IOException($"'{path}' is not a folder.");

        return entry.FinalPath;
    }

    public static SafeFileHandle OpenRead(string path, string root)
    {
        SafeFileHandle handle = Open(path, GenericRead | ReadAttributes | Synchronize, FILE_CREATION_DISPOSITION.OPEN_EXISTING, false);

        try
        {
            Entry entry = Check(handle, path, root);

            if (entry.IsDirectory)
                throw new IOException($"'{path}' is a folder.");

            if (!entry.IsOtherReparsePoint)
                return handle;

            // Not a link: open it normally so the file system's filter can supply the data,
            // and make sure the same file came back.
            SafeFileHandle reopened = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(path), GenericRead | ReadAttributes | Synchronize, FILE_SHARE_MODE.FILE_SHARE_READ, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL, null);

            if (reopened.IsInvalid)
                throw Failure(path);

            if (!string.Equals(FinalPath.Of(reopened), entry.FinalPath, StringComparison.OrdinalIgnoreCase))
            {
                reopened.Dispose();
                throw new UnsafeFileException($"'{path}' changed while it was being opened.");
            }

            handle.Dispose();
            return reopened;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    /// A new file that did not exist before. An existing entry of that name, a link
    /// included, makes this fail rather than open or follow it.
    /// </summary>
    public static SafeFileHandle CreateNew(string path, string root)
    {
        SafeFileHandle handle = Open(path, GenericWrite | ReadAttributes | DeleteAccess | Synchronize, FILE_CREATION_DISPOSITION.CREATE_NEW, false);

        try
        {
            Check(handle, path, root);
            return handle;
        }
        catch
        {
            MarkForDeletion(handle);
            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gives an open file a new name in the same folder, replacing what has that name. A
    /// link with that name is replaced as a name; what it pointed to is not touched.
    /// </summary>
    public static void Rename(SafeFileHandle handle, string destination, string root)
    {
        string full = Path.GetFullPath(destination);

        if (!IsInside(full, root))
            throw new UnsafeFileException($"'{full}' is outside '{root}'.");

        int nameOffset = (int)Marshal.OffsetOf<RenameHeader>(nameof(RenameHeader.FileNameLength)) + sizeof(uint);
        int nameBytes = full.Length * sizeof(char);
        byte[] buffer = new byte[nameOffset + nameBytes + sizeof(char)];

        fixed (byte* pointer = buffer)
        {
            RenameHeader* header = (RenameHeader*)pointer;
            header->Flags = RenameReplaceIfExists | RenamePosixSemantics;
            header->RootDirectory = 0;
            header->FileNameLength = (uint)nameBytes;

            fixed (char* name = full)
                Buffer.MemoryCopy(name, pointer + nameOffset, nameBytes, nameBytes);

            HANDLE raw = (HANDLE)handle.DangerousGetHandle();

            if (PInvoke.SetFileInformationByHandle(raw, (FILE_INFO_BY_HANDLE_CLASS)FileRenameInfoEx, pointer, (uint)buffer.Length))
                return;

            // File systems without the extended form take the classic one, where the first
            // field is a single "replace" byte.
            header->Flags = 1;

            if (PInvoke.SetFileInformationByHandle(raw, (FILE_INFO_BY_HANDLE_CLASS)FileRenameInfo, pointer, (uint)buffer.Length))
                return;
        }

        throw Failure(destination);
    }

    /// <summary>
    /// Deletes a file inside <paramref name="root"/>. Returns false when there was nothing
    /// to delete. A link is refused and left in place, and so is what it points to.
    /// </summary>
    public static bool Delete(string path, string root)
    {
        SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(Path.GetFullPath(path)), DeleteAccess | ReadAttributes | Synchronize, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS, null);

        using (handle)
        {
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();

                if (error is (int)WIN32_ERROR.ERROR_FILE_NOT_FOUND or (int)WIN32_ERROR.ERROR_PATH_NOT_FOUND)
                    return false;

                throw new IOException($"'{path}' could not be opened: {new Win32Exception(error).Message}", error);
            }

            Entry entry = Check(handle, path, root);

            if (entry.IsDirectory)
                throw new IOException($"'{path}' is a folder.");

            if (!MarkForDeletion(handle))
                throw Failure(path);

            return true;
        }
    }

    /// <summary>
    /// True when <paramref name="path"/> is an ordinary file inside <paramref name="root"/>.
    /// </summary>
    public static bool IsFile(string path, string root)
    {
        SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(Path.GetFullPath(path)), ReadAttributes | Synchronize, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS, null);

        using (handle)
        {
            if (handle.IsInvalid)
                return false;

            Entry entry = Describe(handle);
            return !entry.IsLink && !entry.IsDirectory && IsInside(entry.FinalPath, root);
        }
    }

    /// <summary>
    /// The entries of a folder inside <paramref name="root"/>, links included so the caller
    /// can see and skip them. A folder that is itself a link is refused.
    /// </summary>
    internal static List<NativeDirectoryEntry> List(string folder, string root)
    {
        using SafeFileHandle handle = Open(folder, ReadData | ReadAttributes | Synchronize, FILE_CREATION_DISPOSITION.OPEN_EXISTING, true);
        Entry entry = Check(handle, folder, root, true);

        if (!entry.IsDirectory)
            throw new IOException($"'{folder}' is not a folder.");

        List<NativeDirectoryEntry> entries = [];
        int error = NativeDirectoryReader.ReadEntries(handle, entries, new byte[ListingBufferSize]);

        if (error != 0)
            throw new IOException($"'{folder}' could not be listed: {new Win32Exception(error).Message}", error);

        return entries;
    }

    public static byte[] ReadAll(string path, string root, int limit)
    {
        using SafeFileHandle handle = OpenRead(path, root);
        using FileStream stream = new FileStream(handle, FileAccess.Read, 1);
        long length = stream.Length;

        if (length > limit)
            throw new IOException($"'{Path.GetFileName(path)}' is larger than Bastion reads.");

        byte[] contents = new byte[length];
        stream.ReadExactly(contents);
        return contents;
    }

    /// <summary>
    /// Writes a whole file so it is never seen half-written: the bytes go to a new file in
    /// the same folder, are flushed to disk, and that file then takes the name.
    /// </summary>
    public static void WriteAll(string path, string root, ReadOnlySpan<byte> contents)
    {
        string temporary = TemporaryName(path);
        SafeFileHandle handle = CreateNew(temporary, root);

        using (handle)
        {
            try
            {
                using FileStream stream = new FileStream(handle, FileAccess.Write, 1);
                stream.Write(contents);
                stream.Flush(true);
                Rename(handle, path, root);
            }
            catch
            {
                MarkForDeletion(handle);
                throw;
            }
        }
    }

    public static string TemporaryName(string path)
    {
        return $"{path}.{Guid.NewGuid():N}.partial";
    }

    public static bool IsInside(string path, string root)
    {
        string trimmedRoot = Path.TrimEndingDirectorySeparator(root);

        if (string.Equals(path, trimmedRoot, StringComparison.OrdinalIgnoreCase))
            return true;

        return path.Length > trimmedRoot.Length + 1 && path.StartsWith(trimmedRoot, StringComparison.OrdinalIgnoreCase) && path[trimmedRoot.Length] == Path.DirectorySeparatorChar;
    }

    internal static bool IsNameSurrogate(uint reparseTag)
    {
        return (reparseTag & NameSurrogateBit) != 0;
    }

    internal static bool MarkForDeletion(SafeFileHandle handle)
    {
        HANDLE raw = (HANDLE)handle.DangerousGetHandle();
        FILE_DISPOSITION_INFO_EX extended = new FILE_DISPOSITION_INFO_EX
        {
            Flags = FILE_DISPOSITION_INFO_EX_FLAGS.FILE_DISPOSITION_FLAG_DELETE | FILE_DISPOSITION_INFO_EX_FLAGS.FILE_DISPOSITION_FLAG_POSIX_SEMANTICS
        };

        if (PInvoke.SetFileInformationByHandle(raw, FILE_INFO_BY_HANDLE_CLASS.FileDispositionInfoEx, &extended, (uint)sizeof(FILE_DISPOSITION_INFO_EX)))
            return true;

        FILE_DISPOSITION_INFO classic = new FILE_DISPOSITION_INFO { DeleteFile = true };
        return PInvoke.SetFileInformationByHandle(raw, FILE_INFO_BY_HANDLE_CLASS.FileDispositionInfo, &classic, (uint)sizeof(FILE_DISPOSITION_INFO));
    }

    private static SafeFileHandle Open(string path, uint access, FILE_CREATION_DISPOSITION disposition, bool folder)
    {
        FILE_FLAGS_AND_ATTRIBUTES flags = FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | (folder ? FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS : FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL);
        FILE_SHARE_MODE share = folder ? FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE : FILE_SHARE_MODE.FILE_SHARE_READ;
        SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(Path.GetFullPath(path)), access, share, null, disposition, flags, null);

        if (handle.IsInvalid)
        {
            Exception failure = Failure(path);
            handle.Dispose();
            throw failure;
        }

        return handle;
    }

    private static Entry Check(SafeFileHandle handle, string path, string root, bool allowRoot = false)
    {
        Entry entry = Describe(handle);

        if (entry.IsLink)
            throw new UnsafeFileException($"'{path}' is a link, so Bastion left it and what it points to alone.");

        if (!IsInside(entry.FinalPath, root) || (!allowRoot && string.Equals(entry.FinalPath, Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase)))
            throw new UnsafeFileException($"'{path}' leads to '{entry.FinalPath}', outside '{root}'.");

        return entry;
    }

    private static Entry Describe(SafeFileHandle handle)
    {
        FILE_ATTRIBUTE_TAG_INFO information = default;

        if (!PInvoke.GetFileInformationByHandleEx((HANDLE)handle.DangerousGetHandle(), FILE_INFO_BY_HANDLE_CLASS.FileAttributeTagInfo, &information, (uint)sizeof(FILE_ATTRIBUTE_TAG_INFO)))
        {
            int error = Marshal.GetLastWin32Error();
            throw new IOException($"A file's details could not be read: {new Win32Exception(error).Message}", error);
        }

        FileAttributes attributes = (FileAttributes)information.FileAttributes;
        bool reparse = (attributes & FileAttributes.ReparsePoint) != 0;
        bool link = reparse && IsNameSurrogate(information.ReparseTag);
        return new Entry(FinalPath.Of(handle), (attributes & FileAttributes.Directory) != 0, link, reparse && !link);
    }

    private static IOException Failure(string path)
    {
        int error = Marshal.GetLastWin32Error();

        if (error == (int)WIN32_ERROR.ERROR_CANT_ACCESS_FILE)
            return new UnsafeFileException($"'{path}' is a link Bastion does not follow.");

        if (error is (int)WIN32_ERROR.ERROR_FILE_NOT_FOUND or (int)WIN32_ERROR.ERROR_PATH_NOT_FOUND)
            return new FileNotFoundException($"'{path}' was not found.", path);

        return new IOException($"'{path}' could not be used: {new Win32Exception(error).Message}", error);
    }
    #endregion

    private readonly record struct Entry(string FinalPath, bool IsDirectory, bool IsLink, bool IsOtherReparsePoint);

    /// <summary>
    /// The fixed start of FILE_RENAME_INFO; the new name follows it.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct RenameHeader
    {
        public uint Flags;
        public nint RootDirectory;
        public uint FileNameLength;
    }
}
