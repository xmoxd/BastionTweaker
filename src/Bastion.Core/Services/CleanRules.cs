using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// The rules shared by planning and deleting: which temporary folder belongs to the
/// account running Bastion, how old a temporary file must be, and how long a plan stays
/// valid. Both sides read them from here so a plan never promises what deleting refuses.
/// </summary>
public static class CleanRules
{
    #region Constants
    private const string TempFolderName = "Temp";
    private const string DefaultLocalAppData = @"AppData\Local";
    private const string UpdateDownloadFolder = @"SoftwareDistribution\Download";
    private const string DeliveryOptimizationCacheFolder = @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache";
    private const string ThumbnailCacheFolder = @"Microsoft\Windows\Explorer";
    private const string ThumbnailCachePrefix = "thumbcache_";
    private const string ThumbnailCacheExtension = ".db";
    private const string RecycleBinFolderName = "$Recycle.Bin";

    /// <summary>
    /// The Disk Cleanup handler that removes Windows Update leftovers.
    /// </summary>
    public const string UpdateCleanupHandler = "Update Cleanup";

    /// <summary>
    /// The Disk Cleanup handler that removes Delivery Optimization files.
    /// </summary>
    public const string DeliveryOptimizationHandler = "Delivery Optimization Files";
    #endregion

    #region Static Fields
    /// <summary>
    /// Temporary files created or written more recently than this are left alone.
    /// </summary>
    public static readonly TimeSpan TemporaryFileMinimumAge = TimeSpan.FromHours(24);

    /// <summary>
    /// A plan older than this is refused instead of applied.
    /// </summary>
    public static readonly TimeSpan PlanLifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a package version's files must have been left unchanged before Full mode
    /// suggests it, counting creation and write times and never last-access times.
    /// </summary>
    public static readonly TimeSpan UnusedPackageMinimumAge = TimeSpan.FromDays(90);
    #endregion

    #region Static Methods
    /// <summary>
    /// The temporary folder of the account running Bastion, or null when that account's
    /// profile is unknown.
    /// </summary>
    public static string? GetCurrentUserTempFolder(StorageLocations locations)
    {
        string? localAppData = GetCurrentUserLocalAppData(locations);

        if (localAppData == null)
            return null;

        return StoragePath.Normalize(Path.Join(localAppData, TempFolderName));
    }

    /// <summary>
    /// The local application data folder of the account running Bastion, or null when that
    /// account's profile is unknown.
    /// </summary>
    public static string? GetCurrentUserLocalAppData(StorageLocations locations)
    {
        if (string.IsNullOrEmpty(locations.CurrentUserProfilePath))
            return null;

        string profilePath = StoragePath.Normalize(locations.CurrentUserProfilePath);
        UserProfileLocation? profile = locations.UserProfiles.FirstOrDefault(candidate => string.Equals(StoragePath.Normalize(candidate.ProfilePath), profilePath, StringComparison.OrdinalIgnoreCase));
        return StoragePath.Normalize(profile != null ? profile.LocalAppDataPath : Path.Join(profilePath, DefaultLocalAppData));
    }

    /// <summary>
    /// The folder Windows Update downloads into, measured to size its leftovers. Bastion
    /// never deletes it; Windows' Update Cleanup does.
    /// </summary>
    public static string GetWindowsUpdateDownloadFolder(StorageLocations locations)
    {
        return StoragePath.Normalize(Path.Join(locations.WindowsDirectory, UpdateDownloadFolder));
    }

    /// <summary>
    /// The Delivery Optimization cache, measured to size it. Bastion never deletes it;
    /// Windows' Delivery Optimization cleanup does.
    /// </summary>
    public static string GetDeliveryOptimizationCacheFolder(StorageLocations locations)
    {
        return StoragePath.Normalize(Path.Join(locations.WindowsDirectory, DeliveryOptimizationCacheFolder));
    }

    /// <summary>
    /// The folder each Windows cleanup handler is sized by, keyed by its category.
    /// </summary>
    public static string? GetWindowsCleanupFolder(StorageCategory category, StorageLocations locations)
    {
        return category switch
        {
            StorageCategory.WindowsUpdateLeftovers => GetWindowsUpdateDownloadFolder(locations),
            StorageCategory.DeliveryOptimizationFiles => GetDeliveryOptimizationCacheFolder(locations),
            _ => null
        };
    }

    /// <summary>
    /// The Disk Cleanup handler that cleans a category, or null for a category Bastion
    /// cleans itself.
    /// </summary>
    public static string? GetWindowsCleanupHandler(StorageCategory category)
    {
        return category switch
        {
            StorageCategory.WindowsUpdateLeftovers => UpdateCleanupHandler,
            StorageCategory.DeliveryOptimizationFiles => DeliveryOptimizationHandler,
            _ => null
        };
    }

    /// <summary>
    /// The Windows Error Reporting folders a clean may empty: the shared report archive and
    /// queue, and the current account's own reports.
    /// </summary>
    public static IReadOnlyList<string> GetErrorReportFolders(StorageLocations locations)
    {
        List<string?> folders =
        [
            Path.Join(locations.ProgramData, @"Microsoft\Windows\WER\ReportArchive"),
            Path.Join(locations.ProgramData, @"Microsoft\Windows\WER\ReportQueue")
        ];
        string? localAppData = GetCurrentUserLocalAppData(locations);

        if (localAppData != null)
            folders.Add(Path.Join(localAppData, @"Microsoft\Windows\WER"));

        return StoragePath.DistinctPaths(folders);
    }

    /// <summary>
    /// The crash dump folders a clean may empty: the current account's CrashDumps and
    /// Windows\Minidump.
    /// </summary>
    public static IReadOnlyList<string> GetCrashDumpFolders(StorageLocations locations)
    {
        List<string?> folders = [Path.Join(locations.WindowsDirectory, "Minidump")];
        string? localAppData = GetCurrentUserLocalAppData(locations);

        if (localAppData != null)
            folders.Add(Path.Join(localAppData, "CrashDumps"));

        return StoragePath.DistinctPaths(folders);
    }

    /// <summary>
    /// The folder holding the current account's thumbnail cache, or null when that
    /// account's profile is unknown.
    /// </summary>
    public static string? GetThumbnailCacheFolder(StorageLocations locations)
    {
        string? localAppData = GetCurrentUserLocalAppData(locations);
        return localAppData != null ? StoragePath.Normalize(Path.Join(localAppData, ThumbnailCacheFolder)) : null;
    }

    /// <summary>
    /// True for a thumbnail cache file, thumbcache_*.db. The icon cache is never one.
    /// </summary>
    public static bool IsThumbnailCacheFile(string fileName)
    {
        return fileName.StartsWith(ThumbnailCachePrefix, StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(ThumbnailCacheExtension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The path that stands for the Recycle Bin, the $Recycle.Bin folder of the system
    /// drive. The bin is emptied through Windows, never by deleting this folder.
    /// </summary>
    public static string GetRecycleBinPath(StorageLocations locations)
    {
        return StoragePath.Normalize(Path.Join(locations.SystemDrive, RecycleBinFolderName));
    }

    /// <summary>
    /// Windows' own temporary folder, Windows\Temp.
    /// </summary>
    public static string GetWindowsTempFolder(StorageLocations locations)
    {
        return StoragePath.Normalize(Path.Join(locations.WindowsDirectory, TempFolderName));
    }

    /// <summary>
    /// The temporary folders of every profile except the account running Bastion. When
    /// that account's profile is unknown, no profile counts as another account's.
    /// </summary>
    public static IReadOnlyList<string> GetOtherUsersTempFolders(StorageLocations locations)
    {
        string? currentUserTemp = GetCurrentUserTempFolder(locations);

        if (currentUserTemp == null)
            return [];

        return locations.UserProfiles
            .Select(profile => StoragePath.Normalize(Path.Join(profile.LocalAppDataPath, TempFolderName)))
            .Where(folder => !string.Equals(folder, currentUserTemp, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// True when a temporary file was neither created nor written in the last 24 hours.
    /// Both times count, because copying or extracting a file keeps its old write time.
    /// </summary>
    public static bool IsOldEnough(DateTimeOffset creationTime, DateTimeOffset lastWriteTime, DateTimeOffset now)
    {
        DateTimeOffset latest = creationTime > lastWriteTime ? creationTime : lastWriteTime;
        return latest <= now - TemporaryFileMinimumAge;
    }

    /// <summary>
    /// True when a package version's newest file, by creation or write time, is older than
    /// 90 days.
    /// </summary>
    public static bool IsUnusedLongEnough(DateTimeOffset newestChange, DateTimeOffset now)
    {
        return newestChange <= now - UnusedPackageMinimumAge;
    }

    /// <summary>
    /// True for the item kinds a person must choose: they are never part of a Quick clean
    /// and never applied from a plan file.
    /// </summary>
    public static bool IsReviewKind(CleanItemKind kind)
    {
        return kind == CleanItemKind.PackageVersion || kind == CleanItemKind.UnverifiedBuildOutput || kind == CleanItemKind.RecycleBinContents || kind == CleanItemKind.BrowserCacheFolder;
    }

    /// <summary>
    /// True when the plan was made less than ten minutes ago and not in the future.
    /// </summary>
    public static bool IsPlanFresh(CleanPlan plan, DateTimeOffset now)
    {
        TimeSpan age = now - plan.CreatedAt;
        return age >= TimeSpan.Zero && age <= PlanLifetime;
    }
    #endregion
}
