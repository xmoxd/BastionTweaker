using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports how much of the Windows component store component cleanup could reclaim, as
/// DISM measures it: backups and disabled features plus cache and temporary data. That is
/// an upper bound, because files of features that can still be turned on stay. The finding
/// is safe, and its only action is compact: Windows' own standard component cleanup, which
/// a clean runs only when asked to, and never with the reset-base option.
/// </summary>
public sealed class ComponentStoreDetector : IStorageDetector
{
    #region Constants
    private const string ComponentStoreFolderName = "WinSxS";
    #endregion

    #region Fields
    private readonly IComponentStoreAnalyzer analyzer;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.ComponentStore;
        }
    }
    #endregion

    public ComponentStoreDetector(IComponentStoreAnalyzer analyzer)
    {
        this.analyzer = analyzer;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        ComponentStoreAnalysis analysis;

        try
        {
            analysis = await analyzer.AnalyzeAsync(cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return new StorageDetectorResult { Issues = [exception.Message] };
        }

        long reclaimable = analysis.BackupsAndDisabledFeatures + analysis.CacheAndTemporaryData;
        IReadOnlyDictionary<string, string> facts = new StorageFacts()
            .Add("actualSize", analysis.ActualSize)
            .Add("explorerReportedSize", analysis.ExplorerReportedSize)
            .Add("sharedWithWindows", analysis.SharedWithWindows)
            .Add("backupsAndDisabledFeatures", analysis.BackupsAndDisabledFeatures)
            .Add("cacheAndTemporaryData", analysis.CacheAndTemporaryData)
            .Add("reclaimablePackages", analysis.ReclaimablePackages)
            .Add("cleanupRecommended", analysis.CleanupRecommended)
            .Add("lastCleanup", analysis.LastCleanup)
            .Build();

        StorageFinding finding = new StorageFinding
        {
            Category = Category,
            Path = Path.Join(locations.WindowsDirectory, ComponentStoreFolderName),
            SizeOnDisk = reclaimable,
            LogicalSize = reclaimable,
            Safety = StorageSafety.Safe,
            ExplanationKey = StorageExplanationKeys.ComponentStore,
            Action = StorageAction.Compact,
            Facts = facts
        };

        return new StorageDetectorResult { Findings = [finding] };
    }
    #endregion
}
