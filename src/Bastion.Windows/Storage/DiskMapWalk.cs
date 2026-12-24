using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Channels;
using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage;

/// <summary>
/// The state of one disk map walk. Folders wait in a channel; a fixed number of workers
/// take a folder, list it natively, add its files to the nearest kept ancestor and queue
/// its subfolders. A pending counter tracks queued and in-progress folders, and the walk
/// ends when it drops to zero. Name-surrogate reparse points (junctions, mount points and
/// symbolic links) are recorded and never queued.
/// </summary>
internal sealed class DiskMapWalk
{
    #region Constants
    private const int BufferSize = 64 * 1024;
    private const int MaxWorkerCount = 32;
    private const uint NameSurrogateFlag = 0x20000000;
    private const uint MountPointTag = 0xA0000003;
    private const uint SymbolicLinkTag = 0xA000000C;
    #endregion

    #region Fields
    private readonly DiskMapOptions options;
    private readonly IProgress<DiskMapProgress>? progress;
    private readonly DiskMapAccumulator root;
    private readonly HashSet<string> excludedFolderNames;
    private readonly HashSet<string> excludedFolderPaths;
    private readonly Channel<WorkItem> queue = Channel.CreateUnbounded<WorkItem>();
    private readonly ConcurrentBag<UnreadableFolder> unreadableFolders = [];
    private readonly ConcurrentBag<SkippedLink> skippedLinks = [];
    private readonly ConcurrentBag<DiskMapFile> matchedFiles = [];
    private readonly Stopwatch stopwatch = new Stopwatch();
    private long pendingCount;
    private long foldersScanned;
    private long filesScanned;
    private long logicalScanned;
    private long allocatedScanned;
    #endregion

    public DiskMapWalk(string rootPath, DiskMapOptions options, IProgress<DiskMapProgress>? progress)
    {
        this.options = options;
        this.progress = progress;
        root = new DiskMapAccumulator(rootPath, 0);
        excludedFolderNames = new HashSet<string>(options.ExcludedFolderNames, StringComparer.OrdinalIgnoreCase);
        excludedFolderPaths = new HashSet<string>(options.ExcludedFolderPaths.Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))), StringComparer.OrdinalIgnoreCase);
    }

    #region Public Methods
    public async Task<DiskMapResult> RunAsync(CancellationToken cancellationToken)
    {
        stopwatch.Start();
        pendingCount = 1;
        queue.Writer.TryWrite(new WorkItem(root.Path, 0, root));

        int workerCount = Math.Clamp(options.MaxParallelism, 1, MaxWorkerCount);

        using (Timer? timer = CreateProgressTimer())
        {
            List<Task> workers = Enumerable.Range(0, workerCount).Select(_ => Task.Run(() => WorkAsync(cancellationToken), cancellationToken)).ToList();
            await Task.WhenAll(workers);
        }

        stopwatch.Stop();
        ReportProgress();

        return new DiskMapResult
        {
            Root = root.ToNode(),
            UnreadableFolders = unreadableFolders.OrderBy(folder => folder.Path, StringComparer.OrdinalIgnoreCase).ToList(),
            SkippedLinks = skippedLinks.OrderBy(link => link.Path, StringComparer.OrdinalIgnoreCase).ToList(),
            MatchedFiles = matchedFiles.OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToList(),
            Elapsed = stopwatch.Elapsed
        };
    }
    #endregion

    #region Private Methods
    private async Task WorkAsync(CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[BufferSize];
        List<NativeDirectoryEntry> entries = [];

        await foreach (WorkItem item in queue.Reader.ReadAllAsync(cancellationToken))
        {
            try
            {
                ReadFolder(item, entries, buffer);
            }
            catch (Exception exception)
            {
                queue.Writer.TryComplete(exception);
                throw;
            }

            if (Interlocked.Decrement(ref pendingCount) == 0)
                queue.Writer.TryComplete();
        }
    }

    private void ReadFolder(WorkItem item, List<NativeDirectoryEntry> entries, byte[] buffer)
    {
        int error = NativeDirectoryReader.ReadEntries(item.Path, entries, buffer);

        if (error != 0)
            unreadableFolders.Add(new UnreadableFolder { Path = item.Path, ErrorCode = error, Reason = new Win32Exception(error).Message });

        long logical = 0;
        long allocated = 0;
        long files = 0;
        long folders = 0;
        long latestWrite = 0;

        foreach (NativeDirectoryEntry entry in entries)
        {
            string entryPath = Path.Join(item.Path, entry.Name);

            if (entry.IsDirectory)
            {
                if (QueueFolder(item, entry, entryPath))
                    folders++;

                continue;
            }

            files++;
            logical += entry.LogicalSize;
            allocated += entry.AllocatedSize;
            latestWrite = Math.Max(latestWrite, entry.LastWriteFileTime);

            if ((options.FileFilter != null && options.FileFilter(entry.Name)) || (options.MatchFilesFromSize > 0 && entry.LogicalSize >= options.MatchFilesFromSize))
                matchedFiles.Add(ToFile(entryPath, entry));
        }

        item.Owner.Add(logical, allocated, files, folders, latestWrite);
        Interlocked.Increment(ref foldersScanned);
        Interlocked.Add(ref filesScanned, files);
        Interlocked.Add(ref logicalScanned, logical);
        Interlocked.Add(ref allocatedScanned, allocated);
    }

    private bool QueueFolder(WorkItem parent, NativeDirectoryEntry entry, string entryPath)
    {
        if (excludedFolderNames.Contains(entry.Name) || excludedFolderPaths.Contains(entryPath))
            return false;

        if (entry.IsReparsePoint && IsNameSurrogate(entry.ReparseTag))
        {
            skippedLinks.Add(new SkippedLink { Path = entryPath, Kind = ClassifyLink(entry.ReparseTag), ReparseTag = entry.ReparseTag });
            return false;
        }

        int depth = parent.Depth + 1;
        DiskMapAccumulator owner = depth <= options.MaxDepth ? parent.Owner.AddChild(entryPath, depth) : parent.Owner;

        Interlocked.Increment(ref pendingCount);
        queue.Writer.TryWrite(new WorkItem(entryPath, depth, owner));
        return true;
    }

    private Timer? CreateProgressTimer()
    {
        if (progress == null)
            return null;

        return new Timer(_ => ReportProgress(), null, options.ProgressInterval, options.ProgressInterval);
    }

    private void ReportProgress()
    {
        progress?.Report(new DiskMapProgress
        {
            FoldersScanned = Interlocked.Read(ref foldersScanned),
            FilesScanned = Interlocked.Read(ref filesScanned),
            LogicalSize = Interlocked.Read(ref logicalScanned),
            AllocatedSize = Interlocked.Read(ref allocatedScanned),
            UnreadableFolderCount = unreadableFolders.Count,
            Elapsed = stopwatch.Elapsed
        });
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// True for reparse points that stand in for another location. Other reparse points,
    /// such as cloud-file placeholders or deduplicated folders, hold their own content and
    /// are walked.
    /// </summary>
    public static bool IsNameSurrogate(uint reparseTag)
    {
        return (reparseTag & NameSurrogateFlag) != 0;
    }

    public static SkippedLinkKind ClassifyLink(uint reparseTag)
    {
        if (reparseTag == MountPointTag)
            return SkippedLinkKind.Junction;

        if (reparseTag == SymbolicLinkTag)
            return SkippedLinkKind.SymbolicLink;

        return SkippedLinkKind.OtherLink;
    }

    public static DiskMapFile ToFile(string path, NativeDirectoryEntry entry)
    {
        return new DiskMapFile
        {
            Path = path,
            LogicalSize = entry.LogicalSize,
            AllocatedSize = entry.AllocatedSize,
            CreationTime = DiskMapAccumulator.ToDateTimeOffset(entry.CreationFileTime) ?? DateTimeOffset.MinValue,
            LastWriteTime = DiskMapAccumulator.ToDateTimeOffset(entry.LastWriteFileTime) ?? DateTimeOffset.MinValue
        };
    }
    #endregion

    private readonly record struct WorkItem(string Path, int Depth, DiskMapAccumulator Owner);
}
