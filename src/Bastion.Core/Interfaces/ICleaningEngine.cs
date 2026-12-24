using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Scans and cleans for the app, in its own process.
/// </summary>
public interface ICleaningEngine
{
    /// <summary>
    /// Scans every storage category but the component store with the saved build folders
    /// and exclusions, plans what a clean would delete and records the plan in the
    /// journal. Nothing is deleted, and DISM is never run.
    /// </summary>
    public Task<CleanScanResult> ScanAsync(IProgress<StorageScanProgress>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// The last component store measurement, or null when it has never been measured.
    /// </summary>
    public ComponentStoreMeasurement? LoadComponentStoreMeasurement();

    /// <summary>
    /// Asks DISM how much component cleanup could reclaim, which takes about ten minutes,
    /// and keeps the answer in place of the last one. Cancelling stops DISM. Throws an
    /// <see cref="InvalidOperationException"/> that says why when DISM cannot measure.
    /// </summary>
    public Task<ComponentStoreMeasurement> MeasureComponentStoreAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Makes a fresh plan from the scan's report, so ages and evidence are judged now,
    /// applies it and records the run in the journal. The component store's standard
    /// cleanup is included only when a measurement is given, sized by it, and then runs
    /// after everything else. The selection narrows the plan to Quick, Full or the ticked
    /// items of Custom mode.
    /// </summary>
    public Task<CleanRun> CleanAsync(CleanScanResult scan, ComponentStoreMeasurement? componentStore, CleanSelection selection, CancellationToken cancellationToken);
}
