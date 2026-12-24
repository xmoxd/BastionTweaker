using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports games of at least <see cref="LargeGameThreshold"/> bytes (or a chosen minimum)
/// installed on the system drive, gathered from every game source. When one reported folder contains
/// another (a launcher folder holding its games), only the inner folders are kept.
/// </summary>
public sealed class GameInstallDetector : IStorageDetector
{
    #region Constants
    /// <summary>
    /// Installs smaller than 4 GiB are not worth moving and are not reported.
    /// </summary>
    public const long LargeGameThreshold = 4L * 1024 * 1024 * 1024;
    #endregion

    #region Fields
    private readonly List<IInstalledGameSource> sources;
    private readonly FolderMeasurer measurer;
    private readonly long minimumSize;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.GameInstall;
        }
    }
    #endregion

    public GameInstallDetector(IEnumerable<IInstalledGameSource> sources, FolderMeasurer measurer) : this(sources, measurer, LargeGameThreshold)
    {
    }

    public GameInstallDetector(IEnumerable<IInstalledGameSource> sources, FolderMeasurer measurer, long minimumSize)
    {
        this.sources = sources.ToList();
        this.measurer = measurer;
        this.minimumSize = minimumSize;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        List<string> issues = [];
        List<InstalledGame> games = [];

        foreach (IInstalledGameSource source in sources)
        {
            try
            {
                games.AddRange(source.GetGames(locations));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is System.Security.SecurityException)
            {
                issues.Add($"A game source could not be read: {exception.Message}");
            }
        }

        List<InstalledGame> candidates = SelectCandidates(games, locations.SystemDrive);
        List<StorageFinding> findings = [];

        foreach (InstalledGame game in candidates)
        {
            FolderMeasurement measurement = await measurer.MeasureAsync(game.InstallPath, cancellationToken);

            if (measurement.Node == null || measurement.Node.AllocatedSize < minimumSize)
                continue;

            findings.Add(new StorageFinding
            {
                Category = Category,
                Path = measurement.Path,
                SizeOnDisk = measurement.Node.AllocatedSize,
                LogicalSize = measurement.Node.LogicalSize,
                Safety = StorageSafety.Review,
                ExplanationKey = StorageExplanationKeys.GameInstall,
                Action = StorageAction.Move,
                UnreadableFolderCount = measurement.UnreadableFolderCount,
                Facts = new StorageFacts().Add("name", game.Name).Add("source", game.Source).Build()
            });
        }

        return new StorageDetectorResult { Findings = findings, Issues = issues };
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Keeps one entry per folder on the system drive and drops folders that contain
    /// another reported folder.
    /// </summary>
    private static List<InstalledGame> SelectCandidates(List<InstalledGame> games, string systemDrive)
    {
        Dictionary<string, InstalledGame> byPath = new Dictionary<string, InstalledGame>(StringComparer.OrdinalIgnoreCase);

        foreach (InstalledGame game in games)
        {
            if (string.IsNullOrWhiteSpace(game.InstallPath) || !Path.IsPathFullyQualified(game.InstallPath))
                continue;

            string path = StoragePath.Normalize(game.InstallPath);

            if (StoragePath.IsSameOrInside(path, systemDrive) && !string.Equals(path, StoragePath.Normalize(systemDrive), StringComparison.OrdinalIgnoreCase))
                byPath.TryAdd(path, game);
        }

        List<string> paths = byPath.Keys.ToList();

        return byPath
            .Where(pair => !paths.Any(other => !string.Equals(other, pair.Key, StringComparison.OrdinalIgnoreCase) && StoragePath.IsSameOrInside(other, pair.Key)))
            .Select(pair => pair.Value)
            .ToList();
    }
    #endregion
}
