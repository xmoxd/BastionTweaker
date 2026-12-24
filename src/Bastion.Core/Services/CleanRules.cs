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
        if (string.IsNullOrEmpty(locations.CurrentUserProfilePath))
            return null;

        string profilePath = StoragePath.Normalize(locations.CurrentUserProfilePath);
        UserProfileLocation? profile = locations.UserProfiles.FirstOrDefault(candidate => string.Equals(StoragePath.Normalize(candidate.ProfilePath), profilePath, StringComparison.OrdinalIgnoreCase));
        string localAppData = profile != null ? profile.LocalAppDataPath : Path.Join(profilePath, DefaultLocalAppData);
        return StoragePath.Normalize(Path.Join(localAppData, TempFolderName));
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
        return kind == CleanItemKind.PackageVersion || kind == CleanItemKind.UnverifiedBuildOutput;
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
