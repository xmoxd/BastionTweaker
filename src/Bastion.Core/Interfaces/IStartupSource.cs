using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Reads one kind of startup entry and turns entries off or on the way Windows does,
/// without deleting anything.
/// </summary>
public interface IStartupSource
{
    /// <summary>
    /// True when this source reads entries at the location.
    /// </summary>
    public bool Reads(StartupLocation location);

    public IReadOnlyList<StartupEntry> Read();

    /// <summary>
    /// Throws <see cref="UnauthorizedAccessException"/> when the change needs rights the
    /// process does not have.
    /// </summary>
    public void SetEnabled(StartupEntry entry, bool enabled);
}
