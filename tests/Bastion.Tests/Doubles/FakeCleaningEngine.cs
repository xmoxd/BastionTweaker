using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Returns a prepared scan, measurement and clean run. A scan or a measurement can be held open
/// until cancelled.
/// </summary>
public sealed class FakeCleaningEngine : ICleaningEngine
{
    #region Properties
    public CleanScanResult? NextScan { get; set; }

    public CleanRun? NextRun { get; set; }

    public Exception? ScanFailure { get; set; }

    /// <summary>
    /// When set, a scan waits for cancellation instead of finishing.
    /// </summary>
    public bool HoldScanUntilCancelled { get; set; }

    public int ScanCount { get; private set; }

    /// <summary>
    /// Runs during each scan with the scan's progress, before the scan returns.
    /// </summary>
    public Func<IProgress<StorageScanProgress>, Task>? DuringScan { get; set; }

    public List<CleanScanResult> Cleaned { get; } = [];

    /// <summary>
    /// The component store measurement each clean was given, in order; null when it was left out.
    /// </summary>
    public List<ComponentStoreMeasurement?> ComponentStoreChoices { get; } = [];

    public List<CleanSelection> Selections { get; } = [];

    /// <summary>
    /// The measurement the store holds; a finished measurement replaces it.
    /// </summary>
    public ComponentStoreMeasurement? StoredMeasurement { get; set; }

    public ComponentStoreMeasurement? NextMeasurement { get; set; }

    public Exception? MeasureFailure { get; set; }

    /// <summary>
    /// When set, a measurement waits for cancellation instead of finishing.
    /// </summary>
    public bool HoldMeasureUntilCancelled { get; set; }

    public int MeasureCount { get; private set; }
    #endregion

    #region Public Methods
    public async Task<CleanScanResult> ScanAsync(IProgress<StorageScanProgress>? progress, CancellationToken cancellationToken)
    {
        ScanCount++;

        if (DuringScan != null && progress != null)
            await DuringScan(progress);

        if (HoldScanUntilCancelled)
            await Task.Delay(Timeout.Infinite, cancellationToken);

        if (ScanFailure != null)
            throw ScanFailure;

        return NextScan ?? throw new InvalidOperationException("No scan was prepared.");
    }

    public ComponentStoreMeasurement? LoadComponentStoreMeasurement()
    {
        return StoredMeasurement;
    }

    public async Task<ComponentStoreMeasurement> MeasureComponentStoreAsync(CancellationToken cancellationToken)
    {
        MeasureCount++;

        if (HoldMeasureUntilCancelled)
            await Task.Delay(Timeout.Infinite, cancellationToken);

        if (MeasureFailure != null)
            throw MeasureFailure;

        StoredMeasurement = NextMeasurement ?? throw new InvalidOperationException("No measurement was prepared.");
        return StoredMeasurement;
    }

    public Task<CleanRun> CleanAsync(CleanScanResult scan, ComponentStoreMeasurement? componentStore, CleanSelection selection, CancellationToken cancellationToken)
    {
        Cleaned.Add(scan);
        ComponentStoreChoices.Add(componentStore);
        Selections.Add(selection);
        return Task.FromResult(NextRun ?? throw new InvalidOperationException("No run was prepared."));
    }
    #endregion
}
