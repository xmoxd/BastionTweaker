using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Makes the files and folders the steps scan: of a given size on disk and, when asked,
/// old enough that a clean may take them.
/// </summary>
public static class Seed
{
    #region Constants
    private const int ChunkSize = 1024 * 1024;
    #endregion

    #region Static Methods
    public static string File(string path, int megabytes, DateTime? time = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        byte[] chunk = new byte[ChunkSize];
        Random.Shared.NextBytes(chunk);

        using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            for (int index = 0; index < Math.Max(megabytes, 1); index++)
                stream.Write(chunk);
        }

        if (time != null)
            Age(path, time.Value);

        return path;
    }

    public static string Text(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    public static void Age(string path, DateTime time)
    {
        if (Directory.Exists(path))
        {
            Directory.SetCreationTimeUtc(path, time);
            Directory.SetLastWriteTimeUtc(path, time);
            Directory.SetLastAccessTimeUtc(path, time);
            return;
        }

        System.IO.File.SetCreationTimeUtc(path, time);
        System.IO.File.SetLastWriteTimeUtc(path, time);
        System.IO.File.SetLastAccessTimeUtc(path, time);
    }

    /// <summary>
    /// Ages a link itself rather than the folder it points to, which the usual calls
    /// would follow the link to.
    /// </summary>
    public static void AgeLink(string link, DateTime time)
    {
        long fileTime = time.ToFileTimeUtc();
        using SafeFileHandle handle = NativeMethods.CreateFileW(link, NativeMethods.WriteAttributesAccess, NativeMethods.ShareAll, IntPtr.Zero, NativeMethods.OpenExisting, NativeMethods.BackupSemantics | NativeMethods.OpenReparsePoint, IntPtr.Zero);

        if (handle.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"The link {link} could not be opened.");

        if (!NativeMethods.SetFileTime(handle, ref fileTime, ref fileTime, ref fileTime))
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"The link {link} could not be aged.");
    }

    /// <summary>
    /// A directory junction, made by Windows' own mklink.
    /// </summary>
    public static void Junction(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        Shell.Require("cmd.exe", "/c", "mklink", "/J", link, target);
    }

    /// <summary>
    /// The runner runs elevated, so what it makes belongs to Administrators. Programs that
    /// run with the user's own rights, git among them, expect the user's folders to belong
    /// to the user.
    /// </summary>
    public static void GiveToUser(string path)
    {
        Shell.Require("icacls.exe", path, "/setowner", WindowsIdentity.GetCurrent().Name, "/T", "/C", "/Q");
    }

    public static void Remove(string path)
    {
        if (Directory.Exists(path))
        {
            // Junctions first, so deleting never reaches through one.
            foreach (string folder in Directory.EnumerateDirectories(path, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Where(folder => new DirectoryInfo(folder).LinkTarget != null).ToList())
                Directory.Delete(folder);

            // Git keeps its objects read-only, which Directory.Delete refuses.
            foreach (string file in Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                FileAttributes attributes = System.IO.File.GetAttributes(file);

                if ((attributes & FileAttributes.ReadOnly) != 0)
                    System.IO.File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
            }

            Directory.Delete(path, true);
        }
        else if (System.IO.File.Exists(path))
        {
            System.IO.File.SetAttributes(path, System.IO.File.GetAttributes(path) & ~FileAttributes.ReadOnly);
            System.IO.File.Delete(path);
        }
    }
    #endregion
}
