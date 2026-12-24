namespace Bastion.Core.Models;

/// <summary>
/// One scan from the app: the full storage report, the request it was made with and the
/// plan of what a clean would delete at the time of the scan.
/// </summary>
public sealed class CleanScanResult
{
    #region Properties
    public required StorageScanRequest Request { get; init; }

    public required StorageScanReport Report { get; init; }

    public required CleanPlan Plan { get; init; }
    #endregion
}
