using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Cleaning;
using Bastion.Windows.UserFiles;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Bastion.Windows.Storage.Moving;

/// <summary>
/// Moves a file or folder to another drive with the signed-in person's own rights.
///
/// Flow:
/// 1. Check, without opening anything for data: the source is not a link, is not a game's
///    folder and is not, inside or holding a system, protected or program folder; every
///    entry is opened as itself (links are never followed) and refused when it is a link,
///    only in the cloud, encrypted for the user by Windows or has more than one hard link;
///    the destination folder is a real folder on another drive, not inside the source, with
///    nothing of the same name in it and room for the copy and a margin.
/// 2. Hold every source file open for reading and deleting with only read sharing, so from
///    here until it is removed nothing can write to, rename or delete it. A file another
///    program has open for writing refuses the move.
/// 3. Copy: create the destination folders and files as new only, check each new file
///    resolves inside the destination, and copy each file (and any alternate data stream)
///    through the held handle while hashing it with SHA-256.
/// 4. Verify: read every copy back and compare its size and hash with the source's.
/// 5. Only when everything is copied and verified, remove each original through the very
///    handle that was held, the same way the cleaner deletes, then the emptied folders.
///
/// A folder move is all or nothing: a failure or cancellation before step 5 removes
/// everything the move created and leaves the source untouched.
/// </summary>
public sealed unsafe class FileMover : IFileMover
{
    #region Constants
    private const int MaxFiles = 100_000;
    private const int CopyBufferSize = 1024 * 1024;
    private const long ProgressEvery = 16L * 1024 * 1024;
    private const long SpaceMargin = 256L * 1024 * 1024;
    private const uint DeleteAccess = 0x00010000;
    private const uint SynchronizeAccess = 0x00100000;
    private const uint ReadAttributesAccess = 0x00000080;
    private const uint WriteAttributesAccess = 0x00000100;
    private const uint ListDirectoryAccess = 0x00000001;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint NameSurrogateFlag = 0x20000000;
    private const uint RecallOnOpen = 0x00040000;
    private const uint RecallOnDataAccess = 0x00400000;
    private const uint Offline = 0x00001000;
    private const uint Encrypted = 0x00004000;
    private const string DefaultStreamName = "::$DATA";
    private const int ListingBufferSize = 64 * 1024;
    private const int StreamBufferSize = 64 * 1024;
    #endregion

    #region Fields
    private readonly IDesktopUserRights userRights;
    private readonly ILargeFileBoundariesSource boundariesSource;
    private readonly TimeProvider timeProvider;
    private readonly bool requireOtherDrive;
    #endregion

    public FileMover(IDesktopUserRights userRights, ILargeFileBoundariesSource boundariesSource, TimeProvider timeProvider) : this(userRights, boundariesSource, timeProvider, true)
    {
    }

    /// <summary>
    /// A mover that may also move within one drive, so tests on a machine with one drive can
    /// exercise every other rule. Bastion itself always requires another drive.
    /// </summary>
    public FileMover(IDesktopUserRights userRights, ILargeFileBoundariesSource boundariesSource, TimeProvider timeProvider, bool requireOtherDrive)
    {
        this.userRights = userRights;
        this.boundariesSource = boundariesSource;
        this.timeProvider = timeProvider;
        this.requireOtherDrive = requireOtherDrive;
    }

    #region Public Methods
    public Task<MoveResult> MoveAsync(MoveRequest request, IProgress<MoveProgress>? progress, CancellationToken cancellationToken)
    {
        // One dedicated thread does the whole move while acting as the signed-in person.
        return Task.Factory.StartNew(() => userRights.Run(() => Move(request, progress, cancellationToken)), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }
    #endregion

    #region Private Methods
    private MoveResult Move(MoveRequest request, IProgress<MoveProgress>? progress, CancellationToken cancellationToken)
    {
        DateTimeOffset startedAt = timeProvider.GetUtcNow();
        string sourcePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.SourcePath));
        string destinationFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.DestinationFolder));
        string destinationPath = Path.Join(destinationFolder, Path.GetFileName(sourcePath));
        MoveSession session = new MoveSession(sourcePath, destinationPath, startedAt);

        try
        {
            Prepare(session, destinationFolder, request.CreateDestinationFolder);
            HoldSources(session);
            cancellationToken.ThrowIfCancellationRequested();
            Copy(session, progress, cancellationToken);
            Verify(session, progress, cancellationToken);
            CopyFolderTimes(session);
        }
        catch (MoveRefusedException refused)
        {
            session.RollBack();
            session.BytesNeeded = refused.BytesNeeded;
            session.BytesFree = refused.BytesFree;
            return session.Result(MoveOutcome.Refused, timeProvider.GetUtcNow(), refused.Refusal, refused.ProblemPath, refused.Detail);
        }
        catch (OperationCanceledException)
        {
            session.RollBack();
            return session.Result(MoveOutcome.Cancelled, timeProvider.GetUtcNow(), MoveRefusal.None, null, null);
        }
        catch (MoveFailedException failed)
        {
            session.RollBack();
            return session.Result(MoveOutcome.Failed, timeProvider.GetUtcNow(), MoveRefusal.None, failed.ProblemPath, failed.Message);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is Win32Exception)
        {
            session.RollBack();
            return session.Result(MoveOutcome.Failed, timeProvider.GetUtcNow(), MoveRefusal.None, null, exception.Message);
        }

        // Everything is copied and verified; from here the originals go.
        progress?.Report(new MoveProgress { Step = 3, BytesDone = session.TotalBytes, BytesTotal = session.TotalBytes });
        bool allRemoved = RemoveOriginals(session);
        session.CloseDestination();
        return session.Result(allRemoved ? MoveOutcome.Moved : MoveOutcome.OriginalsLeft, timeProvider.GetUtcNow(), MoveRefusal.None, session.FirstLeftOriginal, null);
    }

    /// <summary>
    /// Step 1: every check that needs no data read, so a refusal touches nothing.
    /// </summary>
    private void Prepare(MoveSession session, string destinationFolder, bool createDestinationFolder)
    {
        LargeFileBoundaries boundaries = boundariesSource.GetBoundaries();

        if (boundaries.FindGame(session.SourcePath) != null)
            throw new MoveRefusedException(MoveRefusal.GameFolder, session.SourcePath);

        if (boundaries.IsForbidden(session.SourcePath))
            throw new MoveRefusedException(MoveRefusal.NotAllowed, session.SourcePath);

        EntryFacts root = Inspect(session.SourcePath, true);
        session.SourceVolume = root.VolumeSerial;
        session.SourceFinalPath = root.FinalPath;

        if (boundaries.FindGame(root.FinalPath) != null)
            throw new MoveRefusedException(MoveRefusal.GameFolder, session.SourcePath);

        if (boundaries.IsForbidden(root.FinalPath))
            throw new MoveRefusedException(MoveRefusal.NotAllowed, session.SourcePath);

        session.IsFolder = root.IsDirectory;

        if (root.IsDirectory)
            InspectFolder(session, session.SourcePath, string.Empty, root);
        else
            session.Files.Add(new SourceFile(session.SourcePath, string.Empty, root));

        if (createDestinationFolder)
        {
            if (StoragePath.IsSameOrInside(destinationFolder, session.SourcePath))
                throw new MoveRefusedException(MoveRefusal.DestinationInsideSource, destinationFolder);

            if (boundaries.IsInsideForbidden(destinationFolder))
                throw new MoveRefusedException(MoveRefusal.NotAllowed, destinationFolder);

            CreateDestinationFolder(session, destinationFolder);
        }

        EntryFacts destination = InspectDestination(destinationFolder);

        if (StoragePath.IsSameOrInside(destination.FinalPath, root.FinalPath))
            throw new MoveRefusedException(MoveRefusal.DestinationInsideSource, destinationFolder);

        if (requireOtherDrive && destination.VolumeSerial == root.VolumeSerial)
            throw new MoveRefusedException(MoveRefusal.SameDrive, destinationFolder);

        if (boundaries.IsInsideForbidden(destination.FinalPath))
            throw new MoveRefusedException(MoveRefusal.NotAllowed, destinationFolder);

        session.DestinationPath = Path.Join(destination.FinalPath, Path.GetFileName(session.SourcePath));
        session.DestinationRoot = destination.FinalPath;

        if (Path.Exists(session.DestinationPath))
            throw new MoveRefusedException(MoveRefusal.DestinationExists, session.DestinationPath);

        session.TotalBytes = session.Files.Sum(file => file.Facts.Length);
        long needed = session.TotalBytes + Math.Max(SpaceMargin, session.TotalBytes / 100);

        if (!PInvoke.GetDiskFreeSpaceEx(destination.FinalPath, out ulong freeToCaller, out _, out _))
            throw new MoveRefusedException(MoveRefusal.DestinationUnavailable, destinationFolder, new Win32Exception(Marshal.GetLastWin32Error()).Message);

        if ((ulong)needed > freeToCaller)
            throw new MoveRefusedException(MoveRefusal.NotEnoughSpace, destinationFolder) { BytesNeeded = needed, BytesFree = (long)freeToCaller };
    }

    /// <summary>
    /// Step 2: opens every source file for reading and deleting, sharing only reading.
    /// </summary>
    private static void HoldSources(MoveSession session)
    {
        foreach (SourceFile file in session.Files)
        {
            SafeFileHandle handle = Open(file.Path, GenericRead | DeleteAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_SEQUENTIAL_SCAN);

            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();

                if (error == (int)WIN32_ERROR.ERROR_SHARING_VIOLATION || error == (int)WIN32_ERROR.ERROR_LOCK_VIOLATION)
                    throw new MoveRefusedException(MoveRefusal.InUse, file.Path);

                throw RefusalFor(error, file.Path);
            }

            file.Handle = handle;
            EntryFacts now = ReadFacts(handle);

            // The entry must still be the one inspected, and still plain local data.
            if (now.FileId != file.Facts.FileId || now.VolumeSerial != file.Facts.VolumeSerial || now.IsReparsePoint || now.Links > 1 || (now.Attributes & (RecallOnOpen | RecallOnDataAccess | Offline | Encrypted)) != 0)
                throw new MoveFailedException("The file changed while the move was being prepared.", file.Path);
        }
    }

    /// <summary>
    /// Step 3: creates the destination as new only and copies every file through its held
    /// handle, hashing what it reads.
    /// </summary>
    private static void Copy(MoveSession session, IProgress<MoveProgress>? progress, CancellationToken cancellationToken)
    {
        long done = 0;
        long lastReported = 0;
        byte[] buffer = new byte[CopyBufferSize];
        progress?.Report(new MoveProgress { Step = 1, BytesDone = 0, BytesTotal = session.TotalBytes });

        if (session.IsFolder)
        {
            foreach (SourceFolder folder in session.Folders)
            {
                string created = Path.Join(session.DestinationPath, folder.RelativePath);

                if (!PInvoke.CreateDirectory(NativeDirectoryReader.ToExtendedPath(created), null))
                {
                    int error = Marshal.GetLastWin32Error();

                    if (error == (int)WIN32_ERROR.ERROR_ALREADY_EXISTS)
                        throw new MoveRefusedException(MoveRefusal.DestinationExists, created);

                    throw new MoveFailedException(new Win32Exception(error).Message, created);
                }

                session.CreatedFolders.Add(created);
                CheckInsideDestination(session, created, true);
            }
        }

        foreach (SourceFile file in session.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string target = session.IsFolder ? Path.Join(session.DestinationPath, file.RelativePath) : session.DestinationPath;
            SafeFileHandle created = CreateNew(target);
            file.Destination = created;
            file.DestinationPath = target;

            CheckHandleInside(session, created, target);

            // The held handles are read and written by position, never wrapped in a stream
            // that would close them.
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long offset = 0;
            int read;

            while ((read = RandomAccess.Read(file.Handle!, buffer, offset)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RandomAccess.Write(created, new ReadOnlySpan<byte>(buffer, 0, read), offset);
                hash.AppendData(buffer, 0, read);
                offset += read;
                done += read;

                if (done - lastReported >= ProgressEvery)
                {
                    lastReported = done;
                    progress?.Report(new MoveProgress { Step = 1, BytesDone = done, BytesTotal = session.TotalBytes });
                }
            }

            if (!PInvoke.FlushFileBuffers((HANDLE)created.DangerousGetHandle()))
                throw new MoveFailedException(new Win32Exception(Marshal.GetLastWin32Error()).Message, target);

            file.Hash = hash.GetHashAndReset();
            file.CopiedLength = RandomAccess.GetLength(created);
            CopyStreams(file);
        }

        progress?.Report(new MoveProgress { Step = 1, BytesDone = session.TotalBytes, BytesTotal = session.TotalBytes });
    }

    /// <summary>
    /// Step 4: reads every copy back and compares its size and hash with the source's, then
    /// gives it the source's times and attributes.
    /// </summary>
    private static void Verify(MoveSession session, IProgress<MoveProgress>? progress, CancellationToken cancellationToken)
    {
        long done = 0;
        long lastReported = 0;
        byte[] buffer = new byte[CopyBufferSize];
        progress?.Report(new MoveProgress { Step = 2, BytesDone = 0, BytesTotal = session.TotalBytes });

        foreach (SourceFile file in session.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long offset = 0;
            int read;

            while ((read = RandomAccess.Read(file.Destination!, buffer, offset)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                hash.AppendData(buffer, 0, read);
                offset += read;
                done += read;

                if (done - lastReported >= ProgressEvery)
                {
                    lastReported = done;
                    progress?.Report(new MoveProgress { Step = 2, BytesDone = done, BytesTotal = session.TotalBytes });
                }
            }

            if (offset != file.Facts.Length || file.CopiedLength != file.Facts.Length || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), file.Hash))
                throw new MoveFailedException("A copy did not match its original.", file.Path);

            SetBasicInformation(file.Destination!, file.Facts, file.DestinationPath!);
        }
    }

    /// <summary>
    /// Copies each alternate data stream of a file, such as the mark Windows puts on
    /// downloaded files, and checks each copy at once.
    /// </summary>
    private static void CopyStreams(SourceFile file)
    {
        foreach (string streamName in ReadStreamNames(file.Handle!, file.Path))
        {
            // Delete sharing lets this open sit beside the file's own held handle; writers are
            // still shut out.
            using SafeFileHandle source = Open(file.Path + streamName, GenericRead | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_DELETE);

            if (source.IsInvalid)
                throw new MoveFailedException(new Win32Exception(Marshal.GetLastWin32Error()).Message, file.Path + streamName);

            using SafeFileHandle target = CreateNew(file.DestinationPath + streamName, true);
            using FileStream input = new FileStream(source, FileAccess.Read, 0);
            using FileStream output = new FileStream(target, FileAccess.ReadWrite, 0);
            input.CopyTo(output);
            output.Flush(true);
            output.Position = 0;
            input.Position = 0;

            if (output.Length != input.Length || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(input), SHA256.HashData(output)))
                throw new MoveFailedException("A copy of an alternate data stream did not match its original.", file.Path + streamName);
        }
    }

    /// <summary>
    /// Gives each created folder its source's times and attributes, deepest first so setting
    /// a parent's times comes after its children are complete.
    /// </summary>
    private static void CopyFolderTimes(MoveSession session)
    {
        if (!session.IsFolder)
            return;

        foreach (SourceFolder folder in session.Folders.AsEnumerable().Reverse())
        {
            string created = Path.Join(session.DestinationPath, folder.RelativePath);
            using SafeFileHandle handle = Open(created, WriteAttributesAccess | ReadAttributesAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE);

            if (!handle.IsInvalid)
                SetBasicInformation(handle, folder.Facts, created);
        }
    }

    /// <summary>
    /// Step 5: removes each original through the handle held since step 2, then each emptied
    /// folder, deepest first, after checking it is still the folder that was inspected.
    /// Returns false when anything original is left.
    /// </summary>
    private static bool RemoveOriginals(MoveSession session)
    {
        bool allRemoved = true;

        foreach (SourceFile file in session.Files)
        {
            int error = HandleDisposition.Delete(file.Handle!);
            file.Handle!.Dispose();

            if (error != 0)
            {
                allRemoved = false;
                session.FirstLeftOriginal ??= file.Path;
            }
        }

        foreach (SourceFolder folder in session.Folders.AsEnumerable().Reverse())
        {
            using SafeFileHandle handle = Open(folder.Path, DeleteAccess | ReadAttributesAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE);

            if (handle.IsInvalid || ReadFacts(handle).FileId != folder.Facts.FileId || HandleDisposition.Delete(handle) != 0)
            {
                allRemoved = false;
                session.FirstLeftOriginal ??= folder.Path;
            }
        }

        return allRemoved;
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Lists a folder through a handle opened on it as itself and inspects every entry.
    /// </summary>
    private static void InspectFolder(MoveSession session, string folderPath, string relativePath, EntryFacts facts)
    {
        session.Folders.Add(new SourceFolder(folderPath, relativePath, facts));
        List<NativeDirectoryEntry> entries = [];
        int error;

        using (SafeFileHandle folder = Open(folderPath, ListDirectoryAccess | ReadAttributesAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE))
        {
            if (folder.IsInvalid)
                throw RefusalFor(Marshal.GetLastWin32Error(), folderPath);

            error = NativeDirectoryReader.ReadEntries(folder, entries, new byte[ListingBufferSize]);
        }

        if (error != 0)
            throw RefusalFor(error, folderPath);

        foreach (NativeDirectoryEntry entry in entries)
        {
            string entryPath = Path.Join(folderPath, entry.Name);
            string entryRelative = Path.Join(relativePath, entry.Name);
            EntryFacts entryFacts = Inspect(entryPath, false);

            if (entryFacts.IsDirectory)
            {
                InspectFolder(session, entryPath, entryRelative, entryFacts);
                continue;
            }

            session.Files.Add(new SourceFile(entryPath, entryRelative, entryFacts));

            if (session.Files.Count > MaxFiles)
                throw new MoveRefusedException(MoveRefusal.TooManyFiles, session.SourcePath);
        }
    }

    /// <summary>
    /// Opens an entry as itself, without following a link, for its facts only, and refuses
    /// anything a copy could not reproduce faithfully.
    /// </summary>
    private static EntryFacts Inspect(string path, bool isRoot)
    {
        using SafeFileHandle handle = Open(path, ReadAttributesAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();

            if (isRoot && IsMissing(error))
                throw new MoveRefusedException(MoveRefusal.SourceMissing, path);

            throw RefusalFor(error, path);
        }

        EntryFacts facts = ReadFacts(handle);

        if ((facts.Attributes & (RecallOnOpen | RecallOnDataAccess | Offline)) != 0)
            throw new MoveRefusedException(MoveRefusal.CloudOnly, path);

        if (facts.IsReparsePoint && (facts.ReparseTag & NameSurrogateFlag) != 0)
            throw new MoveRefusedException(isRoot ? MoveRefusal.SourceIsLink : MoveRefusal.HoldsLink, path);

        if ((facts.Attributes & Encrypted) != 0)
            throw new MoveRefusedException(MoveRefusal.Encrypted, path);

        if (!facts.IsDirectory && facts.Links > 1)
            throw new MoveRefusedException(MoveRefusal.HardLinks, path);

        return facts;
    }

    /// <summary>
    /// Creates the destination folder and any missing folder above it, one level at a time
    /// and as new only. A folder that already exists is used only when it is a real folder,
    /// never a link. What is created is listed first in the session's created folders, so a
    /// move that does not finish removes it last, once it is empty again.
    /// </summary>
    private static void CreateDestinationFolder(MoveSession session, string destinationFolder)
    {
        string? root = Path.GetPathRoot(destinationFolder);

        if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(destinationFolder))
            throw new MoveRefusedException(MoveRefusal.DestinationUnavailable, destinationFolder);

        string current = root;

        foreach (string part in destinationFolder[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Join(current, part);

            if (PInvoke.CreateDirectory(NativeDirectoryReader.ToExtendedPath(current), null))
            {
                session.CreatedFolders.Add(current);
                continue;
            }

            int error = Marshal.GetLastWin32Error();

            if (error != (int)WIN32_ERROR.ERROR_ALREADY_EXISTS)
                throw new MoveRefusedException(MoveRefusal.DestinationUnavailable, current, new Win32Exception(error).Message);

            InspectDestination(current);
        }
    }

    private static EntryFacts InspectDestination(string destinationFolder)
    {
        using SafeFileHandle handle = Open(destinationFolder, ReadAttributesAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE);

        if (handle.IsInvalid)
            throw new MoveRefusedException(MoveRefusal.DestinationUnavailable, destinationFolder, new Win32Exception(Marshal.GetLastWin32Error()).Message);

        EntryFacts facts = ReadFacts(handle);

        // A link as the destination could send the copy anywhere.
        if (!facts.IsDirectory || facts.IsReparsePoint)
            throw new MoveRefusedException(MoveRefusal.DestinationUnavailable, destinationFolder);

        return facts;
    }

    private static SafeFileHandle Open(string path, uint access, FILE_SHARE_MODE share, FILE_FLAGS_AND_ATTRIBUTES extraFlags = 0)
    {
        return PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(path), access, share, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | extraFlags, null);
    }

    /// <summary>
    /// Creates a file that must not exist yet, shared with nobody while the move writes it.
    /// </summary>
    private static SafeFileHandle CreateNew(string path, bool isStream = false)
    {
        // A stream of a file the move holds open must share delete with that handle, and
        // needs no delete access of its own: it goes with its file.
        uint access = isStream ? GenericRead | GenericWrite | SynchronizeAccess : GenericRead | GenericWrite | DeleteAccess | SynchronizeAccess;
        FILE_SHARE_MODE share = isStream ? FILE_SHARE_MODE.FILE_SHARE_DELETE : 0;
        SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(path), access, share, null, FILE_CREATION_DISPOSITION.CREATE_NEW, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL, null);

        if (!handle.IsInvalid)
            return handle;

        int error = Marshal.GetLastWin32Error();
        handle.Dispose();

        if (error == (int)WIN32_ERROR.ERROR_FILE_EXISTS || error == (int)WIN32_ERROR.ERROR_ALREADY_EXISTS)
            throw new MoveRefusedException(MoveRefusal.DestinationExists, path);

        throw new MoveFailedException(new Win32Exception(error).Message, path);
    }

    /// <summary>
    /// Checks a folder the move just created is still a plain folder inside the destination.
    /// </summary>
    private static void CheckInsideDestination(MoveSession session, string createdPath, bool isFolder)
    {
        using SafeFileHandle handle = Open(createdPath, ReadAttributesAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE);

        if (handle.IsInvalid)
            throw new MoveFailedException(new Win32Exception(Marshal.GetLastWin32Error()).Message, createdPath);

        EntryFacts facts = ReadFacts(handle);

        if (facts.IsReparsePoint || facts.IsDirectory != isFolder || !StoragePath.IsSameOrInside(facts.FinalPath, session.DestinationRoot))
            throw new MoveFailedException("Something in the destination changed while the move was writing it.", createdPath);
    }

    private static void CheckHandleInside(MoveSession session, SafeFileHandle handle, string path)
    {
        string finalPath = FinalPath.Of(handle);
        string root = session.IsFolder ? session.DestinationPath : session.DestinationRoot;

        if (!StoragePath.IsSameOrInside(finalPath, root))
            throw new MoveFailedException("Something in the destination changed while the move was writing it.", path);
    }

    private static EntryFacts ReadFacts(SafeFileHandle handle)
    {
        HANDLE raw = (HANDLE)handle.DangerousGetHandle();
        FILE_ATTRIBUTE_TAG_INFO tag = default;
        FILE_STANDARD_INFO standard = default;
        FILE_BASIC_INFO basic = default;
        FILE_ID_INFO id = default;

        if (!PInvoke.GetFileInformationByHandleEx(raw, FILE_INFO_BY_HANDLE_CLASS.FileAttributeTagInfo, &tag, (uint)sizeof(FILE_ATTRIBUTE_TAG_INFO)) ||
            !PInvoke.GetFileInformationByHandleEx(raw, FILE_INFO_BY_HANDLE_CLASS.FileStandardInfo, &standard, (uint)sizeof(FILE_STANDARD_INFO)) ||
            !PInvoke.GetFileInformationByHandleEx(raw, FILE_INFO_BY_HANDLE_CLASS.FileBasicInfo, &basic, (uint)sizeof(FILE_BASIC_INFO)) ||
            !PInvoke.GetFileInformationByHandleEx(raw, FILE_INFO_BY_HANDLE_CLASS.FileIdInfo, &id, (uint)sizeof(FILE_ID_INFO)))
        {
            int error = Marshal.GetLastWin32Error();
            throw new IOException(new Win32Exception(error).Message, error);
        }

        UInt128 fileId = ReadFileId(id);
        return new EntryFacts(FinalPath.Of(handle), tag.FileAttributes, tag.ReparseTag, (tag.FileAttributes & (uint)FileAttributes.Directory) != 0, (tag.FileAttributes & (uint)FileAttributes.ReparsePoint) != 0, standard.NumberOfLinks, standard.EndOfFile, id.VolumeSerialNumber, fileId, basic);
    }

    private static UInt128 ReadFileId(FILE_ID_INFO id)
    {
        ReadOnlySpan<byte> bytes = new ReadOnlySpan<byte>(id.FileId.Identifier.Value, 16);
        return new UInt128(BitConverter.ToUInt64(bytes[8..]), BitConverter.ToUInt64(bytes[..8]));
    }

    /// <summary>
    /// The names of a file's alternate data streams, such as ":Zone.Identifier:$DATA".
    /// </summary>
    private static List<string> ReadStreamNames(SafeFileHandle handle, string path)
    {
        List<string> names = [];
        byte[] buffer = new byte[StreamBufferSize];

        fixed (byte* start = buffer)
        {
            if (!PInvoke.GetFileInformationByHandleEx((HANDLE)handle.DangerousGetHandle(), FILE_INFO_BY_HANDLE_CLASS.FileStreamInfo, start, (uint)buffer.Length))
            {
                int error = Marshal.GetLastWin32Error();

                // A file with no data stream at all, or a file system without streams.
                if (error == (int)WIN32_ERROR.ERROR_HANDLE_EOF || error == (int)WIN32_ERROR.ERROR_INVALID_PARAMETER || error == (int)WIN32_ERROR.ERROR_NOT_SUPPORTED)
                    return names;

                throw new MoveFailedException(new Win32Exception(error).Message, path);
            }

            uint offset = 0;

            while (true)
            {
                FILE_STREAM_INFO* entry = (FILE_STREAM_INFO*)(start + offset);
                string name = new string((char*)&entry->StreamName, 0, (int)(entry->StreamNameLength / sizeof(char)));

                if (!string.Equals(name, DefaultStreamName, StringComparison.Ordinal))
                    names.Add(name);

                if (entry->NextEntryOffset == 0)
                    break;

                offset += entry->NextEntryOffset;
            }
        }

        return names;
    }

    private static void SetBasicInformation(SafeFileHandle handle, EntryFacts source, string path)
    {
        const uint keptAttributes = (uint)(FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive | FileAttributes.NotContentIndexed);
        FILE_BASIC_INFO basic = source.Basic;
        basic.FileAttributes = source.Attributes & keptAttributes;

        if (basic.FileAttributes == 0 && !source.IsDirectory)
            basic.FileAttributes = (uint)FileAttributes.Normal;

        if (!PInvoke.SetFileInformationByHandle((HANDLE)handle.DangerousGetHandle(), FILE_INFO_BY_HANDLE_CLASS.FileBasicInfo, &basic, (uint)sizeof(FILE_BASIC_INFO)))
            throw new MoveFailedException(new Win32Exception(Marshal.GetLastWin32Error()).Message, path);
    }

    private static MoveRefusedException RefusalFor(int error, string path)
    {
        if (error == (int)WIN32_ERROR.ERROR_SHARING_VIOLATION || error == (int)WIN32_ERROR.ERROR_LOCK_VIOLATION)
            return new MoveRefusedException(MoveRefusal.InUse, path);

        if (IsMissing(error))
            return new MoveRefusedException(MoveRefusal.SourceMissing, path);

        return new MoveRefusedException(MoveRefusal.AccessDenied, path, new Win32Exception(error).Message);
    }

    private static bool IsMissing(int error)
    {
        return error == (int)WIN32_ERROR.ERROR_FILE_NOT_FOUND || error == (int)WIN32_ERROR.ERROR_PATH_NOT_FOUND;
    }
    #endregion

    private readonly record struct EntryFacts(string FinalPath, uint Attributes, uint ReparseTag, bool IsDirectory, bool IsReparsePoint, uint Links, long Length, ulong VolumeSerial, UInt128 FileId, FILE_BASIC_INFO Basic);

    private sealed class SourceFile
    {
        public SourceFile(string path, string relativePath, EntryFacts facts)
        {
            Path = path;
            RelativePath = relativePath;
            Facts = facts;
        }

        public string Path { get; }

        public string RelativePath { get; }

        public EntryFacts Facts { get; }

        public SafeFileHandle? Handle { get; set; }

        public SafeFileHandle? Destination { get; set; }

        public string? DestinationPath { get; set; }

        public byte[] Hash { get; set; } = [];

        public long CopiedLength { get; set; }
    }

    private sealed record SourceFolder(string Path, string RelativePath, EntryFacts Facts);

    /// <summary>
    /// Everything one move holds open or created, so a refusal, failure or cancellation can
    /// undo exactly what the move did and nothing else.
    /// </summary>
    private sealed class MoveSession
    {
        public MoveSession(string sourcePath, string destinationPath, DateTimeOffset startedAt)
        {
            SourcePath = sourcePath;
            DestinationPath = destinationPath;
            StartedAt = startedAt;
        }

        public string SourcePath { get; }

        public string SourceFinalPath { get; set; } = string.Empty;

        public ulong SourceVolume { get; set; }

        public string DestinationPath { get; set; }

        public string DestinationRoot { get; set; } = string.Empty;

        public DateTimeOffset StartedAt { get; }

        public bool IsFolder { get; set; }

        public long TotalBytes { get; set; }

        public string? FirstLeftOriginal { get; set; }

        public long BytesNeeded { get; set; }

        public long BytesFree { get; set; }

        public List<SourceFile> Files { get; } = [];

        public List<SourceFolder> Folders { get; } = [];

        public List<string> CreatedFolders { get; } = [];

        /// <summary>
        /// Removes every file and folder the move created, through handles opened as
        /// themselves, and lets go of the originals untouched.
        /// </summary>
        public void RollBack()
        {
            foreach (SourceFile file in Files)
            {
                if (file.Destination != null)
                {
                    HandleDisposition.Delete(file.Destination);
                    file.Destination.Dispose();
                    file.Destination = null;
                }

                file.Handle?.Dispose();
                file.Handle = null;
            }

            foreach (string folder in CreatedFolders.AsEnumerable().Reverse())
            {
                using SafeFileHandle handle = Open(folder, DeleteAccess | ReadAttributesAccess | SynchronizeAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE);

                if (!handle.IsInvalid && !ReadFacts(handle).IsReparsePoint)
                    HandleDisposition.Delete(handle);
            }

            CreatedFolders.Clear();
        }

        public void CloseDestination()
        {
            foreach (SourceFile file in Files)
            {
                file.Destination?.Dispose();
                file.Destination = null;
            }
        }

        public MoveResult Result(MoveOutcome outcome, DateTimeOffset finishedAt, MoveRefusal refusal, string? problemPath, string? detail)
        {
            bool moved = outcome == MoveOutcome.Moved || outcome == MoveOutcome.OriginalsLeft;
            return new MoveResult
            {
                Outcome = outcome,
                Refusal = refusal,
                SourcePath = SourcePath,
                DestinationPath = DestinationPath,
                ProblemPath = problemPath,
                Detail = detail,
                BytesMoved = moved ? TotalBytes : 0,
                FileCount = moved ? Files.Count : 0,
                BytesNeeded = BytesNeeded,
                BytesFree = BytesFree,
                StartedAt = StartedAt,
                FinishedAt = finishedAt
            };
        }
    }

    private sealed class MoveRefusedException : Exception
    {
        public MoveRefusedException(MoveRefusal refusal, string problemPath, string? detail = null) : base(detail ?? refusal.ToString())
        {
            Refusal = refusal;
            ProblemPath = problemPath;
            Detail = detail;
        }

        public MoveRefusal Refusal { get; }

        public string ProblemPath { get; }

        public string? Detail { get; }

        public long BytesNeeded { get; init; }

        public long BytesFree { get; init; }
    }

    private sealed class MoveFailedException : Exception
    {
        public MoveFailedException(string message, string problemPath) : base(message)
        {
            ProblemPath = problemPath;
        }

        public string ProblemPath { get; }
    }
}
