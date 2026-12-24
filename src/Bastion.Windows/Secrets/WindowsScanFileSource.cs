using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Vault.Interfaces;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Storage;
using Bastion.Windows.UserFiles;
using Microsoft.Win32.SafeHandles;

namespace Bastion.Windows.Secrets;

/// <summary>
/// The desktop user's Desktop, Documents and Downloads folders for the exposed-secret
/// scan, listed and read with that person's rights. Links are never entered: a linked
/// folder is not listed and a linked file is not read. Deleting an original after "Move
/// to vault" uses the same deleter as Clean, also with that person's rights.
/// </summary>
public sealed class WindowsScanFileSource : IScanFileSource
{
    #region Constants
    private const int MaximumDepth = 16;
    private const int MaximumFiles = 60_000;
    private const int StreamBufferSize = 64 * 1024;
    #endregion

    #region Static Fields
    private static readonly string[] skippedFolders = ["node_modules", "$RECYCLE.BIN", "System Volume Information"];
    #endregion

    #region Fields
    private readonly IDesktopUserRights rights;
    #endregion

    public WindowsScanFileSource(IDesktopUserRights rights)
    {
        this.rights = rights;
    }

    #region Public Methods
    /// <summary>
    /// The folders the scan looks in, as Windows reports them for the desktop user.
    /// </summary>
    public IReadOnlyList<string> Roots()
    {
        List<string> roots = [];

        foreach (Guid folder in new[] { KnownFolders.Desktop, KnownFolders.Documents, KnownFolders.Downloads })
        {
            try
            {
                string path = rights.KnownFolder(folder);

                if (Directory.Exists(path) && !roots.Contains(path, StringComparer.OrdinalIgnoreCase))
                    roots.Add(path);
            }
            catch (InvalidOperationException)
            {
                // A folder this account does not have.
            }
        }

        return roots;
    }

    public IEnumerable<(string Path, long Length)> Files(string root, CancellationToken cancellationToken)
    {
        return rights.Run(() => List(root, cancellationToken));
    }

    public string? ReadText(string path, string root, int maximumBytes)
    {
        return rights.Run(() =>
        {
            try
            {
                using SafeFileHandle handle = SafeUserFiles.OpenRead(path, ResolveRoot(root));
                using FileStream stream = new FileStream(handle, FileAccess.Read, 1);
                byte[] buffer = new byte[(int)Math.Min(maximumBytes, stream.Length)];
                int read = stream.ReadAtLeast(buffer, buffer.Length, false);

                try
                {
                    return Encoding.UTF8.GetString(buffer, 0, read);
                }
                finally
                {
                    Array.Clear(buffer);
                }
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        });
    }

    public Stream OpenFile(string path, string root)
    {
        return rights.Run<Stream>(() =>
        {
            SafeFileHandle handle = SafeUserFiles.OpenRead(path, ResolveRoot(root));
            return new FileStream(handle, FileAccess.Read, StreamBufferSize);
        });
    }

    public string? Delete(string path, string root)
    {
        return rights.Run(() =>
        {
            try
            {
                HandleDeleter deleter = new HandleDeleter([], new ExclusionList([]));
                List<CleanSkip> skipped = [];
                CleanDeletion deletion = deleter.Delete(new DeleteTarget { Path = Path.GetFullPath(path), ResolvedRoot = ResolveRoot(root) }, CleanItemKind.TemporaryEntry, skipped);

                if (deletion.Removed)
                    return null;

                CleanSkip? skip = skipped.FirstOrDefault();
                return skip == null ? "The file could not be deleted." : $"{skip.Reason}: {skip.Detail}";
            }
            catch (IOException exception)
            {
                return exception.Message;
            }
        });
    }
    #endregion

    #region Static Methods
    private static string ResolveRoot(string root)
    {
        return FinalPath.Resolve(root);
    }

    private static List<(string Path, long Length)> List(string root, CancellationToken cancellationToken)
    {
        List<(string Path, long Length)> files = [];
        string resolvedRoot;

        try
        {
            resolvedRoot = ResolveRoot(root);
        }
        catch (IOException)
        {
            return files;
        }

        Stack<(string Folder, int Depth)> pending = new Stack<(string Folder, int Depth)>();
        pending.Push((root, 0));

        while (pending.Count > 0 && files.Count < MaximumFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string folder, int depth) = pending.Pop();
            List<NativeDirectoryEntry> entries;

            try
            {
                entries = SafeUserFiles.List(folder, resolvedRoot);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (NativeDirectoryEntry entry in entries)
            {
                // A link is not entered or read; neither is anything it points to.
                if (entry.IsReparsePoint && SafeUserFiles.IsNameSurrogate(entry.ReparseTag))
                    continue;

                string path = Path.Join(folder, entry.Name);

                if (entry.IsDirectory)
                {
                    if (depth < MaximumDepth && !skippedFolders.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
                        pending.Push((path, depth + 1));
                }
                else
                {
                    files.Add((path, entry.LogicalSize));
                }
            }
        }

        return files;
    }
    #endregion
}
