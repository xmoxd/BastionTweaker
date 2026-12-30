using System.ComponentModel;
using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Storage;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Deletes a plan item through handles, checking every entry at the moment it is deleted.
///
/// Each file, folder and link is opened with FILE_FLAG_OPEN_REPARSE_POINT, so a link is
/// opened as itself and never followed. The final path of the open handle must lie
/// strictly inside the allowed root; the entry is then deleted through that same handle,
/// so what was checked is what goes. A link is removed as a link. A folder is listed
/// through its handle, its entries are handled the same way, and it is removed only once
/// it is empty. Anything that fails a rule or cannot be deleted is recorded as a skip and
/// the rest continues.
///
/// Protected folders (Windows\Installer, ProgramData\Package Cache, the component store)
/// and excluded paths are checked here too, by the path as listed and by the final path,
/// so nothing inside one is deleted whatever plan or target the deleter is handed.
///
/// A temporary file another program has open can be handed to Windows to delete at the
/// next restart. It is opened again with only the right to read its attributes and must
/// pass the same rules (a plain file, strictly inside the root, not protected, not
/// excluded, old enough) before it is; it is then recorded as removed at restart.
/// </summary>
public sealed unsafe class HandleDeleter
{
    #region Constants
    private const uint DeleteAccess = 0x00010000;
    private const uint SynchronizeAccess = 0x00100000;
    private const uint ReadAttributesAccess = 0x00000080;
    private const uint ListDirectoryAccess = 0x00000001;
    private const int ListingBufferSize = 64 * 1024;
    #endregion

    #region Static Fields
    private static readonly string[] projectExtensions = [".csproj", ".fsproj", ".vbproj", ".vcxproj", ".wapproj", ".sqlproj"];
    #endregion

    #region Fields
    private readonly List<string> protectedPaths = [];
    private readonly ExclusionList exclusions;
    private readonly IRestartDeleter? restartDeleter;
    #endregion

    /// <summary>
    /// Creates a deleter that refuses everything inside the protected folders and the
    /// excluded paths, each both as named and as Windows resolves it.
    /// </summary>
    public HandleDeleter(IEnumerable<ProtectedFolder> protectedFolders, ExclusionList exclusions) : this(protectedFolders, exclusions, null)
    {
    }

    /// <summary>
    /// Like the other constructor; with <paramref name="restartDeleter"/>, files in use of a
    /// target that allows it are handed to Windows to delete at the next restart.
    /// </summary>
    public HandleDeleter(IEnumerable<ProtectedFolder> protectedFolders, ExclusionList exclusions, IRestartDeleter? restartDeleter)
    {
        this.restartDeleter = restartDeleter;
        this.exclusions = new ExclusionList(exclusions.Paths.Concat(exclusions.Paths.Select(FinalPath.TryResolve)));

        foreach (ProtectedFolder folder in protectedFolders)
        {
            protectedPaths.Add(StoragePath.Normalize(folder.Path));
            string? resolved = FinalPath.TryResolve(folder.Path);

            if (resolved != null)
                protectedPaths.Add(resolved);
        }
    }

    #region Public Methods
    /// <summary>
    /// Deletes what it may of the target, adds a skip for everything left in place, and
    /// returns what was deleted.
    /// </summary>
    public CleanDeletion Delete(DeleteTarget target, CleanItemKind kind, List<CleanSkip> skipped)
    {
        DeleteRun run = new DeleteRun(target, skipped);
        bool removed = DeleteEntry(run, target.Path, true, true);

        return new CleanDeletion
        {
            Path = target.Path,
            Kind = kind,
            Removed = removed,
            FileCount = run.FileCount,
            FolderCount = run.FolderCount,
            LinkCount = run.LinkCount,
            BytesFreed = run.BytesFreed
        };
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Deletes one entry and, for a folder, everything in it. Returns true when the entry
    /// is gone afterwards.
    /// </summary>
    private bool DeleteEntry(DeleteRun run, string path, bool expectFolder, bool isItem)
    {
        string? protectedPath = FindProtectedFolder(path);

        if (protectedPath != null)
        {
            run.Skip(path, CleanSkipReason.Protected, $"Inside the protected folder '{protectedPath}'.");
            return false;
        }

        string? excludedPath = exclusions.FindExcluding(path);

        if (excludedPath != null)
        {
            run.Skip(path, CleanSkipReason.Excluded, $"Inside the excluded path '{excludedPath}'.");
            return false;
        }

        uint access = DeleteAccess | ReadAttributesAccess | SynchronizeAccess | (expectFolder ? ListDirectoryAccess : 0);
        using SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(path), access, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT, null);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();

            // An entry inside a folder that vanished on its own is simply gone.
            if (IsMissing(error) && !isItem)
                return true;

            CleanSkipReason reason = ToSkipReason(error);

            if (reason == CleanSkipReason.InUse && TryRemoveAtRestart(run, path))
                return false;

            run.Skip(path, reason, new Win32Exception(error).Message);
            return false;
        }

        EntryInformation information;

        try
        {
            information = ReadInformation(handle);
        }
        catch (IOException exception)
        {
            run.Skip(path, CleanSkipReason.Failed, exception.Message);
            return false;
        }

        protectedPath = FindProtectedFolder(information.FinalPath);

        if (protectedPath != null)
        {
            run.Skip(path, CleanSkipReason.Protected, $"Resolves to '{information.FinalPath}', inside the protected folder '{protectedPath}'.");
            return false;
        }

        excludedPath = exclusions.FindExcluding(information.FinalPath);

        if (excludedPath != null)
        {
            run.Skip(path, CleanSkipReason.Excluded, $"Resolves to '{information.FinalPath}', inside the excluded path '{excludedPath}'.");
            return false;
        }

        if (!IsStrictlyInside(information.FinalPath, run.Target.ResolvedRoot))
        {
            run.Skip(path, CleanSkipReason.OutsideAllowedRoot, $"Resolves to '{information.FinalPath}'.");
            return false;
        }

        if (information.IsReparsePoint)
            return DeleteLink(run, handle, path, information);

        if (information.IsDirectory && !expectFolder)
        {
            run.Skip(path, CleanSkipReason.Changed, "A file became a folder while it was being deleted.");
            return false;
        }

        if (information.IsDirectory)
            return DeleteFolder(run, handle, path, information, isItem);

        if (!IsOldEnough(run, information))
        {
            run.Skip(path, CleanSkipReason.TooRecent, null);
            return false;
        }

        if (!DeleteThroughHandle(run, handle, path))
            return false;

        run.FileCount++;
        run.BytesFreed += information.AllocatedSize;
        return true;
    }

    private bool DeleteFolder(DeleteRun run, SafeFileHandle handle, string path, EntryInformation information, bool isItem)
    {
        if (isItem && run.Target.IsBuildOutput && !HasProjectFileBeside(information.FinalPath))
        {
            run.Skip(path, CleanSkipReason.NoProjectFile, null);
            return false;
        }

        if (isItem && run.Target.IsBuildOutput && run.Target.RequiresBuildEvidence && !BuildOutputEvidence.IsVerified(information.FinalPath))
        {
            run.Skip(path, CleanSkipReason.NoBuildEvidence, "No project.assets.json or *.nuget.g.props file in the obj folder.");
            return false;
        }

        List<NativeDirectoryEntry> entries = [];
        int listingError = NativeDirectoryReader.ReadEntries(handle, entries, new byte[ListingBufferSize]);

        if (listingError != 0)
        {
            run.Skip(path, ToSkipReason(listingError), new Win32Exception(listingError).Message);
            return false;
        }

        bool allGone = true;

        foreach (NativeDirectoryEntry entry in entries)
        {
            if (!DeleteEntry(run, Path.Join(path, entry.Name), entry.IsDirectory, false))
                allGone = false;
        }

        if (!allGone)
            return false;

        // A folder that was already empty counts by its own age; one emptied here goes.
        if (entries.Count == 0 && !IsOldEnough(run, information))
        {
            run.Skip(path, CleanSkipReason.TooRecent, null);
            return false;
        }

        if (!DeleteThroughHandle(run, handle, path))
            return false;

        run.FolderCount++;
        return true;
    }

    /// <summary>
    /// Hands a file in use to Windows to delete at the next restart, when the target allows
    /// it and the file passes every rule a deletion would. Returns true, with the file
    /// recorded as removed at restart, when it was handed over.
    /// </summary>
    private bool TryRemoveAtRestart(DeleteRun run, string path)
    {
        if (restartDeleter == null || !run.Target.RemoveAtRestartWhenInUse)
            return false;

        using SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(path), ReadAttributesAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT, null);

        if (handle.IsInvalid)
            return false;

        EntryInformation information;

        try
        {
            information = ReadInformation(handle);
        }
        catch (IOException)
        {
            return false;
        }

        if (information.IsDirectory || information.IsReparsePoint || !IsOldEnough(run, information))
            return false;

        if (FindProtectedFolder(information.FinalPath) != null || exclusions.FindExcluding(information.FinalPath) != null || !IsStrictlyInside(information.FinalPath, run.Target.ResolvedRoot))
            return false;

        if (!restartDeleter.ScheduleDelete(information.FinalPath))
            return false;

        run.Skip(path, CleanSkipReason.RemovedAtRestart, null);
        return true;
    }

    /// <summary>
    /// Returns the protected folder the path is, or is inside, or null.
    /// </summary>
    private string? FindProtectedFolder(string path)
    {
        return protectedPaths.FirstOrDefault(protectedPath => StoragePath.IsSameOrInside(path, protectedPath));
    }
    #endregion

    #region Static Methods
    private static bool DeleteLink(DeleteRun run, SafeFileHandle handle, string path, EntryInformation information)
    {
        if (!DiskMapWalk.IsNameSurrogate(information.ReparseTag))
        {
            run.Skip(path, CleanSkipReason.SpecialFile, $"Reparse tag 0x{information.ReparseTag:X8}.");
            return false;
        }

        if (!IsOldEnough(run, information))
        {
            run.Skip(path, CleanSkipReason.TooRecent, null);
            return false;
        }

        // The handle was opened on the link itself, so this removes only the link.
        if (!DeleteThroughHandle(run, handle, path))
            return false;

        run.LinkCount++;
        return true;
    }
    private static EntryInformation ReadInformation(SafeFileHandle handle)
    {
        HANDLE rawHandle = (HANDLE)handle.DangerousGetHandle();
        FILE_ATTRIBUTE_TAG_INFO tagInformation = default;
        FILE_BASIC_INFO basicInformation = default;
        FILE_STANDARD_INFO standardInformation = default;

        if (!PInvoke.GetFileInformationByHandleEx(rawHandle, FILE_INFO_BY_HANDLE_CLASS.FileAttributeTagInfo, &tagInformation, (uint)sizeof(FILE_ATTRIBUTE_TAG_INFO)) ||
            !PInvoke.GetFileInformationByHandleEx(rawHandle, FILE_INFO_BY_HANDLE_CLASS.FileBasicInfo, &basicInformation, (uint)sizeof(FILE_BASIC_INFO)) ||
            !PInvoke.GetFileInformationByHandleEx(rawHandle, FILE_INFO_BY_HANDLE_CLASS.FileStandardInfo, &standardInformation, (uint)sizeof(FILE_STANDARD_INFO)))
        {
            int error = Marshal.GetLastWin32Error();
            throw new IOException($"The entry's information could not be read: {new Win32Exception(error).Message}", error);
        }

        FileAttributes attributes = (FileAttributes)tagInformation.FileAttributes;

        return new EntryInformation(
            FinalPath.Of(handle),
            (attributes & FileAttributes.Directory) != 0,
            (attributes & FileAttributes.ReparsePoint) != 0,
            tagInformation.ReparseTag,
            ToTime(basicInformation.CreationTime),
            ToTime(basicInformation.LastWriteTime),
            standardInformation.AllocationSize);
    }

    /// <summary>
    /// Marks the entry for deletion through its handle, or records why it could not be.
    /// </summary>
    private static bool DeleteThroughHandle(DeleteRun run, SafeFileHandle handle, string path)
    {
        int error = HandleDisposition.Delete(handle);

        if (error == 0)
            return true;

        CleanSkipReason reason = error == (int)WIN32_ERROR.ERROR_DIR_NOT_EMPTY ? CleanSkipReason.Changed : ToSkipReason(error);
        run.Skip(path, reason, new Win32Exception(error).Message);
        return false;
    }

    private static bool IsOldEnough(DeleteRun run, EntryInformation information)
    {
        if (run.Target.AgeReference == null)
            return true;

        return CleanRules.IsOldEnough(information.CreationTime, information.LastWriteTime, run.Target.AgeReference.Value);
    }

    private static bool HasProjectFileBeside(string folderFinalPath)
    {
        string? projectFolder = Path.GetDirectoryName(folderFinalPath);

        if (projectFolder == null)
            return false;

        try
        {
            return Directory.EnumerateFiles(projectFolder).Any(file => projectExtensions.Any(extension => file.EndsWith(extension, StringComparison.OrdinalIgnoreCase)));
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// True when the path is inside the root and is not the root itself.
    /// </summary>
    private static bool IsStrictlyInside(string path, string root)
    {
        string normalizedRoot = Path.TrimEndingDirectorySeparator(root);
        string normalizedPath = Path.TrimEndingDirectorySeparator(path);

        if (normalizedPath.Length <= normalizedRoot.Length + 1)
            return false;

        return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase) && normalizedPath[normalizedRoot.Length] == Path.DirectorySeparatorChar;
    }

    private static bool IsMissing(int error)
    {
        return error == (int)WIN32_ERROR.ERROR_FILE_NOT_FOUND || error == (int)WIN32_ERROR.ERROR_PATH_NOT_FOUND;
    }

    private static CleanSkipReason ToSkipReason(int error)
    {
        if (IsMissing(error))
            return CleanSkipReason.Missing;

        if (error == (int)WIN32_ERROR.ERROR_SHARING_VIOLATION || error == (int)WIN32_ERROR.ERROR_LOCK_VIOLATION || error == (int)WIN32_ERROR.ERROR_USER_MAPPED_FILE)
            return CleanSkipReason.InUse;

        if (error == (int)WIN32_ERROR.ERROR_ACCESS_DENIED)
            return CleanSkipReason.AccessDenied;

        return CleanSkipReason.Failed;
    }

    private static DateTimeOffset ToTime(long fileTime)
    {
        return DiskMapAccumulator.ToDateTimeOffset(fileTime) ?? DateTimeOffset.MinValue;
    }
    #endregion

    private readonly record struct EntryInformation(string FinalPath, bool IsDirectory, bool IsReparsePoint, uint ReparseTag, DateTimeOffset CreationTime, DateTimeOffset LastWriteTime, long AllocatedSize);

    /// <summary>
    /// The counts and skips of deleting one target.
    /// </summary>
    private sealed class DeleteRun
    {
        #region Fields
        private readonly List<CleanSkip> skipped;
        #endregion

        #region Properties
        public DeleteTarget Target { get; }

        public long FileCount { get; set; }

        public long FolderCount { get; set; }

        public long LinkCount { get; set; }

        public long BytesFreed { get; set; }
        #endregion

        public DeleteRun(DeleteTarget target, List<CleanSkip> skipped)
        {
            Target = target;
            this.skipped = skipped;
        }

        #region Public Methods
        public void Skip(string path, CleanSkipReason reason, string? detail)
        {
            skipped.Add(new CleanSkip { Path = path, Reason = reason, Detail = detail });
        }
        #endregion
    }
}
