using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// What Large files does to an item: move it to the Recycle Bin or to another drive, and
/// keep each one that happened for History.
///
/// The Recycle Bin move follows the same rules as Locked files: it runs through the same
/// helper with the signed-in person's own rights, and when an item cannot go to the Recycle
/// Bin nothing is deleted. A game's folder and anything in a system, protected or installed
/// program's folder is refused before anything happens.
/// </summary>
public sealed class LargeFileActions
{
    #region Constants
    private const string MovedFromPrefix = "Moved from ";
    #endregion

    #region Fields
    private readonly ILargeFileBoundariesSource boundariesSource;
    private readonly IUnlockFileSystem fileSystem;
    private readonly IFileMover mover;
    private readonly IActivityJournal journal;
    private readonly IStorageLocationsProvider locationsProvider;
    private readonly TimeProvider timeProvider;
    #endregion

    public LargeFileActions(ILargeFileBoundariesSource boundariesSource, IUnlockFileSystem fileSystem, IFileMover mover, IActivityJournal journal, IStorageLocationsProvider locationsProvider, TimeProvider timeProvider)
    {
        this.boundariesSource = boundariesSource;
        this.fileSystem = fileSystem;
        this.mover = mover;
        this.journal = journal;
        this.locationsProvider = locationsProvider;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public async Task<LargeFileRecycleResult> RecycleAsync(LargeFileItem item, CancellationToken cancellationToken)
    {
        LargeFileBoundaries boundaries = boundariesSource.GetBoundaries();

        if (!Path.IsPathFullyQualified(item.Path) || boundaries.FindGame(item.Path) != null || boundaries.IsForbidden(item.Path))
            return LargeFileRecycleResult.Refused;

        RecycleResult result = await fileSystem.MoveToRecycleBinAsync(Path.GetFullPath(item.Path), cancellationToken);

        switch (result)
        {
            case RecycleResult.Moved:
                journal.Write(new ActivityRecord { Id = Guid.NewGuid().ToString("N"), Kind = ActivityKind.MovedToRecycleBin, At = timeProvider.GetUtcNow(), Path = item.Path, Bytes = item.SizeOnDisk, FileCount = (int)Math.Min(item.FileCount, int.MaxValue) });
                return LargeFileRecycleResult.Moved;
            case RecycleResult.NoRecycleBin:
                return LargeFileRecycleResult.NoRecycleBin;
            case RecycleResult.NoRights:
                return LargeFileRecycleResult.NoRights;
            default:
                return LargeFileRecycleResult.Failed;
        }
    }

    /// <summary>
    /// Moves the item, creating its destination folder, and keeps a finished move for History.
    /// </summary>
    public async Task<MoveResult> MoveAsync(string sourcePath, string destinationFolder, IProgress<MoveProgress>? progress, CancellationToken cancellationToken)
    {
        MoveRequest request = new MoveRequest { SourcePath = sourcePath, DestinationFolder = destinationFolder, CreateDestinationFolder = true };
        MoveResult result = await mover.MoveAsync(request, progress, cancellationToken);

        if (result.Outcome == MoveOutcome.Moved || result.Outcome == MoveOutcome.OriginalsLeft)
            journal.Write(new ActivityRecord { Id = Guid.NewGuid().ToString("N"), Kind = ActivityKind.FileMoved, At = result.FinishedAt, Path = result.SourcePath, Destination = result.DestinationPath, Bytes = result.BytesMoved, FileCount = (int)Math.Min(result.FileCount, int.MaxValue) });

        return result;
    }

    /// <summary>
    /// The folder a move to <paramref name="destinationRoot"/> puts the item in.
    /// </summary>
    public string GetDestinationFolder(string sourcePath, string destinationRoot)
    {
        return GetDestinationFolder(sourcePath, destinationRoot, locationsProvider.GetLocations(new StorageScanRequest()).CurrentUserProfilePath);
    }

    /// <summary>
    /// The game an item belongs to, when it is a game's folder or lies in one.
    /// </summary>
    public InstalledGame? FindGame(string path)
    {
        return boundariesSource.GetBoundaries().FindGame(path);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// "Moved from C" on the destination drive, then the item's folder as it is under your
    /// user folder, or under its drive when it is not in your user folder: so
    /// C:\Users\alex\Videos\Recordings goes into D:\Moved from C\Videos.
    /// </summary>
    public static string GetDestinationFolder(string sourcePath, string destinationRoot, string? userProfile)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourcePath));
        string sourceRoot = Path.GetPathRoot(full) ?? string.Empty;
        string parent = Path.GetDirectoryName(full) ?? sourceRoot;
        string letter = sourceRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, Path.VolumeSeparatorChar);
        string relative = userProfile != null && StoragePath.IsSameOrInside(parent, userProfile) ? Path.GetRelativePath(userProfile, parent) : Path.GetRelativePath(sourceRoot, parent);

        if (string.Equals(relative, ".", StringComparison.Ordinal))
            relative = string.Empty;

        return Path.TrimEndingDirectorySeparator(Path.Join(destinationRoot, MovedFromPrefix + letter, relative));
    }
    #endregion
}
