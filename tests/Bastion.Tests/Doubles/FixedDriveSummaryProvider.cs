using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Reports the drives a test sets, so space can change between refreshes.
/// </summary>
public sealed class FixedDriveSummaryProvider : IDriveSummaryProvider
{
    #region Properties
    public List<DriveSummary> Drives { get; } = [];
    #endregion

    #region Public Methods
    public IReadOnlyList<DriveSummary> GetDrives()
    {
        return Drives.ToList();
    }
    #endregion
}
