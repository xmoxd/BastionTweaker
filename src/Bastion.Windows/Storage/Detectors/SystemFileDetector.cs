using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports the page files and the hibernation file next to how much they are used: the
/// page file's current and peak usage, and whether hibernation or fast startup keeps the
/// hibernation file. Both are controlled by Windows settings, never by deleting files.
/// </summary>
public sealed class SystemFileDetector : IStorageDetector
{
    #region Constants
    private const string HibernationFileName = "hiberfil.sys";
    #endregion

    #region Fields
    private readonly ISystemFileSettings settings;
    private readonly IDiskMap diskMap;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.SystemFile;
        }
    }
    #endregion

    public SystemFileDetector(ISystemFileSettings settings, IDiskMap diskMap)
    {
        this.settings = settings;
        this.diskMap = diskMap;
    }

    #region Public Methods
    public Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        List<StorageFinding> findings = [];

        foreach (PageFileUsage pageFile in settings.GetPageFiles())
        {
            DiskMapFile? file = diskMap.GetFile(pageFile.Path);
            IReadOnlyDictionary<string, string> facts = new StorageFacts()
                .Add("configuredSize", pageFile.AllocatedSize)
                .Add("currentUsage", pageFile.CurrentUsage)
                .Add("peakUsage", pageFile.PeakUsage)
                .Build();

            findings.Add(CreateFinding(pageFile.Path, file?.AllocatedSize ?? pageFile.AllocatedSize, file?.LogicalSize ?? pageFile.AllocatedSize, StorageExplanationKeys.PageFile, facts));
        }

        DiskMapFile? hibernationFile = diskMap.GetFile(Path.Join(locations.SystemDrive, HibernationFileName));

        if (hibernationFile != null)
        {
            HibernationSettings hibernation = settings.GetHibernationSettings();
            IReadOnlyDictionary<string, string> facts = new StorageFacts()
                .Add("hibernationEnabled", hibernation.HibernationEnabled)
                .Add("fastStartupEnabled", hibernation.FastStartupEnabled)
                .Add("inUse", hibernation.HibernationEnabled || hibernation.FastStartupEnabled)
                .Build();

            findings.Add(CreateFinding(hibernationFile.Path, hibernationFile.AllocatedSize, hibernationFile.LogicalSize, StorageExplanationKeys.HibernationFile, facts));
        }

        return Task.FromResult(new StorageDetectorResult { Findings = findings });
    }
    #endregion

    #region Private Methods
    private StorageFinding CreateFinding(string path, long sizeOnDisk, long logicalSize, string explanationKey, IReadOnlyDictionary<string, string> facts)
    {
        return new StorageFinding
        {
            Category = Category,
            Path = path,
            SizeOnDisk = sizeOnDisk,
            LogicalSize = logicalSize,
            Safety = StorageSafety.Review,
            ExplanationKey = explanationKey,
            Action = StorageAction.SettingsChange,
            Facts = facts
        };
    }
    #endregion
}
