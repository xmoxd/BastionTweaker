namespace Bastion.Core.Models;

/// <summary>
/// What freeing memory did: available memory before and after, and how many processes
/// gave back memory they were not using.
/// </summary>
public sealed class MemoryFreeResult
{
    #region Properties
    public required MemoryStatus Before { get; init; }

    public required MemoryStatus After { get; init; }

    public required int TrimmedCount { get; init; }

    public long FreedBytes
    {
        get
        {
            return Math.Max(0, After.AvailableBytes - Before.AvailableBytes);
        }
    }
    #endregion
}
