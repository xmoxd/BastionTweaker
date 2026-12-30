using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports the cache folders of the account's browser profiles for review, and nothing
/// else in them: never cookies, history, passwords, sessions or site storage. A cache can
/// be cleaned only while its browser is closed; while it runs, the finding has no action
/// and says to close the browser.
/// </summary>
public sealed class BrowserCacheDetector : IStorageDetector
{
    #region Constants
    private const string BrowserFact = "browser";
    private const string ProfileFact = "profile";
    #endregion

    #region Fields
    private readonly FolderMeasurer measurer;
    private readonly IRunningProcesses runningProcesses;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.BrowserCache;
        }
    }
    #endregion

    public BrowserCacheDetector(FolderMeasurer measurer, IRunningProcesses runningProcesses)
    {
        this.measurer = measurer;
        this.runningProcesses = runningProcesses;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        string? localAppData = CleanRules.GetCurrentUserLocalAppData(locations);

        if (localAppData == null)
            return new StorageDetectorResult();

        List<StorageFinding> findings = [];
        Dictionary<string, bool> running = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (BrowserProfile profile in BrowserCacheRules.GetProfiles(localAppData))
        {
            foreach (string cacheName in profile.CacheFolderNames)
            {
                FolderMeasurement measurement = await measurer.MeasureAsync(Path.Join(profile.Path, cacheName), cancellationToken);

                if (measurement.Node == null || measurement.Node.AllocatedSize == 0)
                    continue;

                if (!running.TryGetValue(profile.ProcessName, out bool isRunning))
                {
                    isRunning = runningProcesses.IsRunning(profile.ProcessName);
                    running[profile.ProcessName] = isRunning;
                }

                findings.Add(new StorageFinding
                {
                    Category = Category,
                    Path = measurement.Path,
                    SizeOnDisk = measurement.Node.AllocatedSize,
                    LogicalSize = measurement.Node.LogicalSize,
                    Safety = StorageSafety.Review,
                    ExplanationKey = isRunning ? StorageExplanationKeys.BrowserCacheBrowserOpen : StorageExplanationKeys.BrowserCache,
                    Action = isRunning ? StorageAction.None : StorageAction.Delete,
                    LastUsed = measurement.Node.LastWriteTime,
                    UnreadableFolderCount = measurement.UnreadableFolderCount,
                    Facts = new StorageFacts().Add(BrowserFact, profile.BrowserName).Add(ProfileFact, Path.GetFileName(profile.Path)).Build()
                });
            }
        }

        return new StorageDetectorResult { Findings = findings };
    }
    #endregion
}
