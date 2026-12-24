using Bastion.Core.Models;

namespace Bastion.Windows.Storage;

/// <summary>
/// The running totals of one kept folder while a walk is in progress. Workers add to it
/// from several threads; it becomes an immutable <see cref="DiskMapNode"/> at the end.
/// </summary>
internal sealed class DiskMapAccumulator
{
    #region Fields
    private readonly List<DiskMapAccumulator> children = [];
    private long logicalSize;
    private long allocatedSize;
    private long fileCount;
    private long folderCount;
    private long latestWriteFileTime;
    #endregion

    #region Properties
    public string Path { get; }

    public int Depth { get; }
    #endregion

    public DiskMapAccumulator(string path, int depth)
    {
        Path = path;
        Depth = depth;
    }

    #region Public Methods
    public DiskMapAccumulator AddChild(string path, int depth)
    {
        DiskMapAccumulator child = new DiskMapAccumulator(path, depth);

        lock (children)
        {
            children.Add(child);
        }

        return child;
    }

    public void Add(long logical, long allocated, long files, long folders, long lastWriteFileTime)
    {
        Interlocked.Add(ref logicalSize, logical);
        Interlocked.Add(ref allocatedSize, allocated);
        Interlocked.Add(ref fileCount, files);
        Interlocked.Add(ref folderCount, folders);
        RaiseLatestWrite(lastWriteFileTime);
    }

    /// <summary>
    /// Builds the node with totals that include every kept child. Call it only after
    /// all workers have finished.
    /// </summary>
    public DiskMapNode ToNode()
    {
        List<DiskMapNode> childNodes = children
            .Select(child => child.ToNode())
            .OrderByDescending(node => node.AllocatedSize)
            .ThenBy(node => node.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        long latest = latestWriteFileTime;

        foreach (DiskMapNode childNode in childNodes)
        {
            if (childNode.LastWriteTime != null)
                latest = Math.Max(latest, childNode.LastWriteTime.Value.UtcDateTime.ToFileTimeUtc());
        }

        return new DiskMapNode
        {
            Path = Path,
            Depth = Depth,
            LogicalSize = logicalSize + childNodes.Sum(node => node.LogicalSize),
            AllocatedSize = allocatedSize + childNodes.Sum(node => node.AllocatedSize),
            FileCount = fileCount + childNodes.Sum(node => node.FileCount),
            FolderCount = folderCount + childNodes.Sum(node => node.FolderCount),
            LastWriteTime = ToDateTimeOffset(latest),
            Children = childNodes
        };
    }
    #endregion

    #region Private Methods
    private void RaiseLatestWrite(long candidate)
    {
        long current = Volatile.Read(ref latestWriteFileTime);

        while (candidate > current)
        {
            long observed = Interlocked.CompareExchange(ref latestWriteFileTime, candidate, current);

            if (observed == current)
                return;

            current = observed;
        }
    }
    #endregion

    #region Static Methods
    public static DateTimeOffset? ToDateTimeOffset(long fileTime)
    {
        if (fileTime <= 0)
            return null;

        return new DateTimeOffset(DateTime.FromFileTimeUtc(fileTime));
    }
    #endregion
}
