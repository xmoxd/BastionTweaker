using Bastion.Vault.Interfaces;
using Microsoft.Win32.SafeHandles;

namespace Bastion.Windows.UserFiles;

/// <summary>
/// A file the person chose, written beside its final name and moved into place on
/// <see cref="Commit"/>. Until then nothing exists at the chosen name; disposing without
/// committing deletes what was written. An existing link at the chosen name is refused.
/// </summary>
public sealed class PendingUserFile : IPendingFile
{
    #region Constants
    private const int StreamBufferSize = 64 * 1024;
    #endregion

    #region Fields
    private readonly IDesktopUserRights rights;
    private readonly SafeFileHandle handle;
    private readonly FileStream stream;
    private readonly string destination;
    private readonly string root;
    private bool committed;
    #endregion

    private PendingUserFile(IDesktopUserRights rights, SafeFileHandle handle, string destination, string root)
    {
        this.rights = rights;
        this.handle = handle;
        this.destination = destination;
        this.root = root;
        stream = new FileStream(handle, FileAccess.Write, StreamBufferSize);
    }

    #region Properties
    public Stream Stream
    {
        get
        {
            return stream;
        }
    }
    #endregion

    #region Public Methods
    public void Commit()
    {
        stream.Flush(true);

        rights.Run(() =>
        {
            RefuseLinkAt(destination, root);
            SafeUserFiles.Rename(handle, destination, root);
        });

        committed = true;
    }

    public void Dispose()
    {
        if (!committed)
            SafeUserFiles.MarkForDeletion(handle);

        stream.Dispose();
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Call inside <see cref="IDesktopUserRights.Run{T}"/>.
    /// </summary>
    internal static PendingUserFile Create(IDesktopUserRights rights, string path)
    {
        string full = Path.GetFullPath(path);
        string root = SafeUserFiles.ResolveFolder(Path.GetDirectoryName(full)!);
        string destination = Path.Join(root, Path.GetFileName(full));
        RefuseLinkAt(destination, root);
        SafeFileHandle handle = SafeUserFiles.CreateNew(SafeUserFiles.TemporaryName(destination), root);
        return new PendingUserFile(rights, handle, destination, root);
    }

    private static void RefuseLinkAt(string path, string root)
    {
        if (File.Exists(path) || Directory.Exists(path))
        {
            FileAttributes attributes = File.GetAttributes(path);

            if ((attributes & FileAttributes.ReparsePoint) != 0 && !SafeUserFiles.IsFile(path, root))
                throw new UnsafeFileException($"'{path}' is a link, so Bastion will not write over it.");

            if ((attributes & FileAttributes.Directory) != 0)
                throw new IOException($"'{path}' is a folder.");
        }
    }
    #endregion
}
