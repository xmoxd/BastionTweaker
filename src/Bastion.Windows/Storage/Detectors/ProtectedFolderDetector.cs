using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports the folders Bastion must never clean, so their size is visible. Every finding
/// is protected and has no action. The component store's size counts files hard-linked
/// into the rest of Windows in full; the component store detector reports what Windows
/// itself says can be reclaimed.
/// </summary>
public sealed class ProtectedFolderDetector : IStorageDetector
{
    #region Fields
    private readonly FolderMeasurer measurer;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.ProtectedFolder;
        }
    }
    #endregion

    public ProtectedFolderDetector(FolderMeasurer measurer)
    {
        this.measurer = measurer;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        ProtectedStoragePolicy policy = new ProtectedStoragePolicy(locations);
        List<StorageFinding> findings = [];
        List<string> issues = [];

        foreach (ProtectedFolder folder in policy.Folders)
        {
            FolderMeasurement measurement = await measurer.MeasureAsync(folder.Path, cancellationToken);

            if (!measurement.Exists)
                continue;

            if (measurement.Node == null)
                issues.Add($"The protected folder '{folder.Path}' could not be read, so its size is unknown.");

            findings.Add(new StorageFinding
            {
                Category = Category,
                Path = folder.Path,
                SizeOnDisk = measurement.Node?.AllocatedSize ?? 0,
                LogicalSize = measurement.Node?.LogicalSize ?? 0,
                Safety = StorageSafety.Protected,
                ExplanationKey = folder.ExplanationKey,
                Action = StorageAction.None,
                UnreadableFolderCount = measurement.UnreadableFolderCount
            });
        }

        return new StorageDetectorResult { Findings = findings, Issues = issues };
    }
    #endregion
}
