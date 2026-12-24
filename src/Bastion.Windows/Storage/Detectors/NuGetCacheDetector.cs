using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports the NuGet folders at the locations the .NET tooling names. The global
/// packages folder needs review (offline builds depend on it); the caches are safe.
/// </summary>
public sealed class NuGetCacheDetector : IStorageDetector
{
    #region Constants
    private const string GlobalPackagesName = "global-packages";
    private const string HttpCacheName = "http-cache";
    private const string TempName = "temp";
    private const string PluginsCacheName = "plugins-cache";
    private const string NameFact = "nugetName";
    #endregion

    #region Fields
    private readonly INuGetLocator locator;
    private readonly FolderMeasurer measurer;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.NuGetCache;
        }
    }
    #endregion

    public NuGetCacheDetector(INuGetLocator locator, FolderMeasurer measurer)
    {
        this.locator = locator;
        this.measurer = measurer;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        IReadOnlyList<NuGetCacheLocation> cacheLocations = await locator.GetLocationsAsync(cancellationToken);
        List<StorageFinding> findings = [];
        List<string> issues = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (NuGetCacheLocation cacheLocation in cacheLocations)
        {
            if (!seen.Add(StoragePath.Normalize(cacheLocation.Path)))
                continue;

            FolderMeasurement measurement = await measurer.MeasureAsync(cacheLocation.Path, cancellationToken);

            if (!measurement.Exists)
                continue;

            if (measurement.Node == null)
            {
                issues.Add($"The NuGet {cacheLocation.Name} folder '{measurement.Path}' could not be read.");
                continue;
            }

            findings.Add(new StorageFinding
            {
                Category = Category,
                Path = measurement.Path,
                SizeOnDisk = measurement.Node.AllocatedSize,
                LogicalSize = measurement.Node.LogicalSize,
                Safety = IsGlobalPackages(cacheLocation.Name) ? StorageSafety.Review : StorageSafety.Safe,
                ExplanationKey = GetExplanationKey(cacheLocation.Name),
                Action = StorageAction.Delete,
                LastUsed = measurement.Node.LastWriteTime,
                UnreadableFolderCount = measurement.UnreadableFolderCount,
                Facts = new StorageFacts().Add(NameFact, cacheLocation.Name).Build()
            });
        }

        return new StorageDetectorResult { Findings = findings, Issues = issues };
    }
    #endregion

    #region Static Methods
    private static bool IsGlobalPackages(string name)
    {
        return string.Equals(name, GlobalPackagesName, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetExplanationKey(string name)
    {
        if (IsGlobalPackages(name))
            return StorageExplanationKeys.NuGetGlobalPackages;

        if (string.Equals(name, HttpCacheName, StringComparison.OrdinalIgnoreCase))
            return StorageExplanationKeys.NuGetHttpCache;

        if (string.Equals(name, TempName, StringComparison.OrdinalIgnoreCase))
            return StorageExplanationKeys.NuGetTemp;

        if (string.Equals(name, PluginsCacheName, StringComparison.OrdinalIgnoreCase))
            return StorageExplanationKeys.NuGetPluginsCache;

        return StorageExplanationKeys.NuGetOther;
    }
    #endregion
}
