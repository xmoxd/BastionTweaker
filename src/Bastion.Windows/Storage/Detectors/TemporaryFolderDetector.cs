using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports temporary folders as safe to clean. Each kind of temporary folder (the
/// current account's, Windows\Temp, other accounts') has its own detector and category;
/// all of them are cleaned only of files neither created nor written in the last 24 hours.
/// A folder that cannot be read becomes an issue instead of a finding.
/// </summary>
public abstract class TemporaryFolderDetector : IStorageDetector
{
    #region Constants
    private const string UserFact = "user";
    #endregion

    #region Fields
    private readonly FolderMeasurer measurer;
    #endregion

    #region Properties
    public abstract StorageCategory Category { get; }
    #endregion

    protected TemporaryFolderDetector(FolderMeasurer measurer)
    {
        this.measurer = measurer;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        List<StorageFinding> findings = [];
        List<string> issues = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (TemporaryFolder folder in GetFolders(locations))
        {
            if (!seen.Add(StoragePath.Normalize(folder.Path)))
                continue;

            FolderMeasurement measurement = await measurer.MeasureAsync(folder.Path, cancellationToken);

            if (!measurement.Exists)
                continue;

            if (measurement.Node == null)
            {
                issues.Add($"The temporary folder '{measurement.Path}' could not be read; run the scan elevated to include it.");
                continue;
            }

            findings.Add(new StorageFinding
            {
                Category = Category,
                Path = measurement.Path,
                SizeOnDisk = measurement.Node.AllocatedSize,
                LogicalSize = measurement.Node.LogicalSize,
                Safety = StorageSafety.Safe,
                ExplanationKey = folder.ExplanationKey,
                Action = StorageAction.Delete,
                LastUsed = measurement.Node.LastWriteTime,
                UnreadableFolderCount = measurement.UnreadableFolderCount,
                Facts = new StorageFacts().Add(UserFact, folder.UserName).Build()
            });
        }

        return new StorageDetectorResult { Findings = findings, Issues = issues };
    }
    #endregion

    #region Protected Methods
    protected abstract IEnumerable<TemporaryFolder> GetFolders(StorageLocations locations);
    #endregion

    /// <summary>
    /// One temporary folder to report, with its explanation and owning account.
    /// </summary>
    protected sealed record TemporaryFolder(string Path, string ExplanationKey, string? UserName);
}
