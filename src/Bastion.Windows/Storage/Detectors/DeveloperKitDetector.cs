using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports kit versions older than the newest one installed beside them: .NET SDKs,
/// versions of each .NET pack (workload and targeting packs), and Windows SDK versions in
/// each part of a Windows Kits root. Older versions may still be needed by projects that
/// target them, and they must be removed through their installer, so every finding needs
/// review and has no action Bastion would take itself.
/// </summary>
public sealed class DeveloperKitDetector : IStorageDetector
{
    #region Constants
    private const string SdkFolderName = "sdk";
    private const string PacksFolderName = "packs";
    private const string KindFact = "kind";
    private const string NameFact = "name";
    private const string VersionFact = "version";
    private const string NewestVersionFact = "newestVersion";
    #endregion

    #region Static Fields
    private static readonly string[] windowsKitParts = ["bin", "Include", "Lib", "Source", "UnionMetadata", "Redist"];
    #endregion

    #region Fields
    private readonly FolderMeasurer measurer;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.DeveloperKit;
        }
    }
    #endregion

    public DeveloperKitDetector(FolderMeasurer measurer)
    {
        this.measurer = measurer;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        List<StorageFinding> findings = [];

        foreach (string dotNetRoot in locations.DotNetRoots)
        {
            await AddOlderVersionsAsync(Path.Join(dotNetRoot, SdkFolderName), "dotnetSdk", ".NET SDK", null, StorageExplanationKeys.DotNetSdk, findings, cancellationToken);

            foreach (string packFolder in FolderListing.ListFolders(Path.Join(dotNetRoot, PacksFolderName), "*"))
            {
                await AddOlderVersionsAsync(packFolder, "dotnetPack", Path.GetFileName(packFolder), null, StorageExplanationKeys.DotNetPack, findings, cancellationToken);
            }
        }

        foreach (string kitsRoot in locations.WindowsKitsRoots)
        {
            string? newestKitVersion = windowsKitParts
                .SelectMany(part => ListVersionFolders(Path.Join(kitsRoot, part)))
                .Select(Path.GetFileName)
                .OfType<string>()
                .Max(KitVersionComparer.Instance);

            foreach (string part in windowsKitParts)
            {
                await AddOlderVersionsAsync(Path.Join(kitsRoot, part), "windowsKit", part, newestKitVersion, StorageExplanationKeys.WindowsKit, findings, cancellationToken);
            }
        }

        return new StorageDetectorResult { Findings = findings };
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Adds a finding for every version folder in the parent that is older than the newest
    /// one, which is either given or found among the parent's own version folders.
    /// </summary>
    private async Task AddOlderVersionsAsync(string parentFolder, string kind, string name, string? newestVersion, string explanationKey, List<StorageFinding> findings, CancellationToken cancellationToken)
    {
        List<string> versionFolders = ListVersionFolders(parentFolder);

        if (versionFolders.Count == 0)
            return;

        string newest = newestVersion ?? versionFolders.Select(folder => Path.GetFileName(folder)).Max(KitVersionComparer.Instance)!;

        foreach (string versionFolder in versionFolders)
        {
            string version = Path.GetFileName(versionFolder);

            if (KitVersionComparer.Instance.Compare(version, newest) >= 0)
                continue;

            FolderMeasurement measurement = await measurer.MeasureAsync(versionFolder, cancellationToken);

            if (measurement.Node == null)
                continue;

            findings.Add(new StorageFinding
            {
                Category = Category,
                Path = measurement.Path,
                SizeOnDisk = measurement.Node.AllocatedSize,
                LogicalSize = measurement.Node.LogicalSize,
                Safety = StorageSafety.Review,
                ExplanationKey = explanationKey,
                Action = StorageAction.None,
                LastUsed = measurement.Node.LastWriteTime,
                UnreadableFolderCount = measurement.UnreadableFolderCount,
                Facts = new StorageFacts().Add(KindFact, kind).Add(NameFact, name).Add(VersionFact, version).Add(NewestVersionFact, newest).Build()
            });
        }
    }
    #endregion

    #region Static Methods
    private static List<string> ListVersionFolders(string parentFolder)
    {
        return FolderListing.ListFolders(parentFolder, "*").Where(folder => KitVersionComparer.IsVersion(Path.GetFileName(folder))).ToList();
    }
    #endregion
}
