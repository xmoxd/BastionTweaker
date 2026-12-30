using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports the account's thumbnail cache as safe to clean: the thumbcache_*.db files
/// directly in its Explorer folder, which Windows makes again when it needs them. The icon
/// cache and everything else in the folder are left out.
/// </summary>
public sealed class ThumbnailCacheDetector : IStorageDetector
{
    #region Constants
    private const string FileCountFact = "fileCount";
    #endregion

    #region Fields
    private readonly IDiskMap diskMap;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.ThumbnailCache;
        }
    }
    #endregion

    public ThumbnailCacheDetector(IDiskMap diskMap)
    {
        this.diskMap = diskMap;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        string? folder = CleanRules.GetThumbnailCacheFolder(locations);

        if (folder == null || !Directory.Exists(folder))
            return new StorageDetectorResult();

        DiskMapResult map = await diskMap.MapAsync(folder, new DiskMapOptions { MaxDepth = 0, FileFilter = CleanRules.IsThumbnailCacheFile }, null, cancellationToken);
        List<DiskMapFile> files = map.MatchedFiles.Where(file => string.Equals(Path.GetDirectoryName(file.Path), folder, StringComparison.OrdinalIgnoreCase)).ToList();

        if (files.Count == 0)
            return new StorageDetectorResult();

        StorageFinding finding = new StorageFinding
        {
            Category = Category,
            Path = folder,
            SizeOnDisk = files.Sum(file => file.AllocatedSize),
            LogicalSize = files.Sum(file => file.LogicalSize),
            Safety = StorageSafety.Safe,
            ExplanationKey = StorageExplanationKeys.ThumbnailCache,
            Action = StorageAction.Delete,
            LastUsed = files.Max(file => file.LastWriteTime),
            Facts = new StorageFacts().Add(FileCountFact, files.Count).Build()
        };

        return new StorageDetectorResult { Findings = [finding] };
    }
    #endregion
}
