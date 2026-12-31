namespace Bastion.Core.Models;

/// <summary>
/// Physical memory at one moment, as Windows counts it. Available memory includes the
/// cache Windows keeps of recently used files, because it hands that back as soon as a
/// program asks for memory.
/// </summary>
public sealed class MemoryStatus
{
    #region Properties
    public required long TotalBytes { get; init; }

    public required long AvailableBytes { get; init; }

    /// <summary>
    /// The file cache, part of the available memory.
    /// </summary>
    public long CachedBytes { get; init; }

    public long InUseBytes
    {
        get
        {
            return Math.Max(0, TotalBytes - AvailableBytes);
        }
    }

    public double UsedPercent
    {
        get
        {
            return TotalBytes > 0 ? InUseBytes * 100d / TotalBytes : 0d;
        }
    }
    #endregion
}
