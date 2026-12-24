using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Reads when Windows last started, and Windows' own record of how long it took.
/// </summary>
public interface IBootTimeSource
{
    /// <summary>
    /// The latest start Windows recorded, or null when there is no record. Windows writes the
    /// record a little after each start, so for a while after a start this is the one before.
    /// </summary>
    public BootRecord? ReadLatest();

    /// <summary>
    /// When Windows last started: now, less the time it has been running.
    /// </summary>
    public DateTimeOffset ReadStartedAt();
}
