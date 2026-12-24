using System.ComponentModel;
using System.Runtime.InteropServices;
using Bastion.Windows.Storage;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Storage.FileSystem;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Resolves paths the way Windows does after opening them: every junction, symbolic link
/// and short name along the way is replaced by what it points at, so two paths that reach
/// the same folder resolve to the same text.
/// </summary>
public static class FinalPath
{
    #region Constants
    private const string ExtendedPathPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";
    private const string UncPrefix = @"\\";
    private const int InitialLength = 512;
    #endregion

    #region Static Methods
    /// <summary>
    /// Opens the file or folder, following links, and returns its final path without the
    /// \\?\ prefix. Throws <see cref="IOException"/> when it cannot be opened.
    /// </summary>
    public static string Resolve(string path)
    {
        using SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(Path.GetFullPath(path)), 0, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS, null);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            throw new IOException($"'{path}' could not be opened: {new Win32Exception(error).Message}", error);
        }

        return Of(handle);
    }

    /// <summary>
    /// Like <see cref="Resolve"/>, but returns null when the path cannot be opened.
    /// </summary>
    public static string? TryResolve(string path)
    {
        try
        {
            return Resolve(path);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Returns the final path of an open handle without the \\?\ prefix.
    /// </summary>
    public static string Of(SafeFileHandle handle)
    {
        char[] buffer = new char[InitialLength];

        while (true)
        {
            // Flags zero ask for the normalized name with a drive letter
            // (FILE_NAME_NORMALIZED | VOLUME_NAME_DOS).
            uint length = PInvoke.GetFinalPathNameByHandle(handle, buffer, default);

            if (length == 0)
            {
                int error = Marshal.GetLastWin32Error();
                throw new IOException($"The final path could not be read: {new Win32Exception(error).Message}", error);
            }

            if (length < buffer.Length)
                return RemovePrefix(new string(buffer, 0, (int)length));

            buffer = new char[length + 1];
        }
    }

    private static string RemovePrefix(string path)
    {
        if (path.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase))
            return string.Concat(UncPrefix, path.AsSpan(ExtendedUncPrefix.Length));

        if (path.StartsWith(ExtendedPathPrefix, StringComparison.Ordinal))
            return path[ExtendedPathPrefix.Length..];

        return path;
    }
    #endregion
}
