using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports a folder only Windows' own Disk Cleanup handler may clean, sized by measuring
/// the folder. The finding is safe and its action is Compact: a clean runs the handler,
/// the way Disk Cleanup does, and never deletes the folder or anything in it itself. A
/// folder that cannot be read becomes an issue instead of a finding.
/// </summary>
public abstract class WindowsCleanupDetector : IStorageDetector
{
    #region Constants
    private const string HandlerFact = "handler";
    #endregion

    #region Fields
    private readonly FolderMeasurer measurer;
    #endregion

    #region Properties
    public abstract StorageCategory Category { get; }

    protected abstract string ExplanationKey { get; }
    #endregion

    protected WindowsCleanupDetector(FolderMeasurer measurer)
    {
        this.measurer = measurer;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        string? folder = CleanRules.GetWindowsCleanupFolder(Category, locations);

        if (folder == null)
            return new StorageDetectorResult();

        FolderMeasurement measurement = await measurer.MeasureAsync(folder, cancellationToken);

        if (!measurement.Exists || measurement.Node?.AllocatedSize == 0)
            return new StorageDetectorResult();

        if (measurement.Node == null)
            return new StorageDetectorResult { Issues = [$"The folder '{measurement.Path}' could not be read; run the scan elevated to include it."] };

        StorageFinding finding = new StorageFinding
        {
            Category = Category,
            Path = measurement.Path,
            SizeOnDisk = measurement.Node.AllocatedSize,
            LogicalSize = measurement.Node.LogicalSize,
            Safety = StorageSafety.Safe,
            ExplanationKey = ExplanationKey,
            Action = StorageAction.Compact,
            LastUsed = measurement.Node.LastWriteTime,
            UnreadableFolderCount = measurement.UnreadableFolderCount,
            Facts = new StorageFacts().Add(HandlerFact, CleanRules.GetWindowsCleanupHandler(Category)).Build()
        };

        return new StorageDetectorResult { Findings = [finding] };
    }
    #endregion
}
