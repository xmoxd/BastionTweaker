using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Finds the checkpoint a Hyper-V differencing disk belongs to. Taking a checkpoint starts a
/// new .avhdx file that holds the changes made after it, so the file created at the moment of
/// a checkpoint is the space that checkpoint keeps in use. When checkpoints of two machines
/// were made at the same moment, the one whose machine keeps its disks in the file's folder
/// wins.
/// </summary>
public static class CheckpointMatcher
{
    #region Static Fields
    /// <summary>
    /// How far apart a checkpoint's time and its file's creation time may be.
    /// </summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(2);
    #endregion

    #region Public Methods
    public static VirtualCheckpointInfo? Match(string filePath, DateTimeOffset fileCreated, IReadOnlyList<VirtualCheckpointInfo> checkpoints)
    {
        string? folder = Path.GetDirectoryName(filePath);
        List<VirtualCheckpointInfo> near = checkpoints.Where(c => (fileCreated - c.CreatedAt).Duration() <= Tolerance).OrderBy(c => (fileCreated - c.CreatedAt).Duration()).ToList();
        if (near.Count == 0)
            return null;

        VirtualCheckpointInfo? sameFolder = near.FirstOrDefault(c => folder != null && c.DiskFolders.Any(f => string.Equals(StoragePath.Normalize(f), StoragePath.Normalize(folder), StringComparison.OrdinalIgnoreCase)));
        return sameFolder ?? near[0];
    }
    #endregion
}
