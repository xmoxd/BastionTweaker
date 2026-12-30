using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports Windows Error Reporting reports and crash dumps as safe to clean: the shared
/// report archive and queue, the account's own reports, the account's CrashDumps folder
/// and Windows\Minidump. A folder that cannot be read becomes an issue instead of a finding.
/// </summary>
public sealed class ErrorReportsDetector : IStorageDetector
{
    #region Fields
    private readonly FolderMeasurer measurer;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.ErrorReports;
        }
    }
    #endregion

    public ErrorReportsDetector(FolderMeasurer measurer)
    {
        this.measurer = measurer;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        List<StorageFinding> findings = [];
        List<string> issues = [];
        IEnumerable<(string Path, string ExplanationKey)> folders = CleanRules.GetErrorReportFolders(locations).Select(folder => (folder, StorageExplanationKeys.ErrorReports))
            .Concat(CleanRules.GetCrashDumpFolders(locations).Select(folder => (folder, StorageExplanationKeys.CrashDumps)));

        foreach ((string path, string explanationKey) in folders)
        {
            FolderMeasurement measurement = await measurer.MeasureAsync(path, cancellationToken);

            if (!measurement.Exists || measurement.Node?.AllocatedSize == 0)
                continue;

            if (measurement.Node == null)
            {
                issues.Add($"The folder '{measurement.Path}' could not be read; run the scan elevated to include it.");
                continue;
            }

            findings.Add(new StorageFinding
            {
                Category = Category,
                Path = measurement.Path,
                SizeOnDisk = measurement.Node.AllocatedSize,
                LogicalSize = measurement.Node.LogicalSize,
                Safety = StorageSafety.Safe,
                ExplanationKey = explanationKey,
                Action = StorageAction.Delete,
                LastUsed = measurement.Node.LastWriteTime,
                UnreadableFolderCount = measurement.UnreadableFolderCount
            });
        }

        return new StorageDetectorResult { Findings = findings, Issues = issues };
    }
    #endregion
}
