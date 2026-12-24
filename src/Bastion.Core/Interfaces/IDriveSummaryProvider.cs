using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Lists the fixed drives that are ready, with their size and free space.
/// </summary>
public interface IDriveSummaryProvider
{
    public IReadOnlyList<DriveSummary> GetDrives();
}
