using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Where Large files may look and what a move may take.
///
/// Never listed or moved: the Windows folder, both Program Files folders, ProgramData,
/// Windows' own folders at each drive's root (the Recycle Bin, System Volume Information,
/// Recovery and the like), the page, hibernation and swap files, the protected folders and
/// every installed program's folder as its uninstall entry names it. A folder that holds
/// one of those is not listed or moved either, though what else it holds may be.
///
/// A game's folder is listed, as a game, but never moved: its launcher moves it.
/// </summary>
public sealed class LargeFileBoundaries
{
    #region Static Fields
    private static readonly string[] driveRootFolders = ["$Recycle.Bin", "System Volume Information", "Recovery", "$WinREAgent", "$SysReset", "$Windows.~BT", "$Windows.~WS", "Config.Msi", "PerfLogs", "Documents and Settings"];
    private static readonly string[] driveRootFiles = ["pagefile.sys", "hiberfil.sys", "swapfile.sys", "DumpStack.log", "DumpStack.log.tmp"];
    #endregion

    #region Fields
    private readonly List<string> forbidden;
    private readonly List<InstalledGame> games;
    #endregion

    #region Properties
    public IReadOnlyList<string> ForbiddenPaths
    {
        get
        {
            return forbidden;
        }
    }
    #endregion

    public LargeFileBoundaries(IEnumerable<string> forbiddenPaths, IEnumerable<InstalledGame> installedGames)
    {
        forbidden = StoragePath.DistinctPaths(forbiddenPaths.Where(Path.IsPathFullyQualified));
        games = installedGames.Where(game => Path.IsPathFullyQualified(game.InstallPath)).ToList();
    }

    #region Public Methods
    /// <summary>
    /// True when the path is, lies inside or holds a folder Large files never touches.
    /// </summary>
    public bool IsForbidden(string path)
    {
        string normalized = StoragePath.Normalize(path);
        return forbidden.Any(root => StoragePath.IsSameOrInside(normalized, root) || StoragePath.IsSameOrInside(root, normalized));
    }

    /// <summary>
    /// True when the path is a forbidden path or lies inside one, but does not merely hold one.
    /// </summary>
    public bool IsInsideForbidden(string path)
    {
        string normalized = StoragePath.Normalize(path);
        return forbidden.Any(root => StoragePath.IsSameOrInside(normalized, root));
    }

    /// <summary>
    /// The game whose folder the path is, lies inside or holds, or null.
    /// </summary>
    public InstalledGame? FindGame(string path)
    {
        string normalized = StoragePath.Normalize(path);
        return games.FirstOrDefault(game => StoragePath.IsSameOrInside(normalized, game.InstallPath) || StoragePath.IsSameOrInside(game.InstallPath, normalized));
    }

    /// <summary>
    /// The game whose folder is exactly the path, or null.
    /// </summary>
    public InstalledGame? FindGameFolder(string path)
    {
        string normalized = StoragePath.Normalize(path);
        return games.FirstOrDefault(game => string.Equals(StoragePath.Normalize(game.InstallPath), normalized, StringComparison.OrdinalIgnoreCase));
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The boundaries for this machine: its system and program folders, the given drive roots'
    /// own system folders and files, the protected folders, every uninstall entry's install
    /// folder that is not a drive root or a user's whole profile, and the installed games.
    /// </summary>
    public static LargeFileBoundaries Create(StorageLocations locations, IEnumerable<string> driveRoots, IEnumerable<UninstallEntry> uninstallEntries, IEnumerable<InstalledGame> installedGames)
    {
        List<string> paths = [locations.WindowsDirectory, locations.ProgramFiles, locations.ProgramFilesX86, locations.ProgramData];
        paths.AddRange(new ProtectedStoragePolicy(locations).Folders.Select(folder => folder.Path));

        foreach (string driveRoot in driveRoots)
        {
            paths.AddRange(driveRootFolders.Select(name => Path.Join(driveRoot, name)));
            paths.AddRange(driveRootFiles.Select(name => Path.Join(driveRoot, name)));
        }

        HashSet<string> wholeFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string driveRoot in driveRoots)
            wholeFolders.Add(StoragePath.Normalize(driveRoot));

        foreach (UserProfileLocation profile in locations.UserProfiles)
        {
            wholeFolders.Add(StoragePath.Normalize(profile.ProfilePath));
            wholeFolders.Add(StoragePath.Normalize(Path.GetDirectoryName(profile.ProfilePath) ?? profile.ProfilePath));
        }

        foreach (UninstallEntry entry in uninstallEntries)
        {
            string? location = entry.InstallLocation?.Trim().Trim('"');

            if (string.IsNullOrEmpty(location) || !Path.IsPathFullyQualified(location))
                continue;

            string normalized = StoragePath.Normalize(location);

            // An entry that names a whole drive or profile would hide everything; it says
            // nothing about where the program itself is.
            if (wholeFolders.Contains(normalized) || Path.GetPathRoot(normalized) == normalized)
                continue;

            paths.Add(normalized);
        }

        List<InstalledGame> games = installedGames.ToList();
        List<string> gameFolders = games.Select(game => StoragePath.Normalize(game.InstallPath)).ToList();

        // A game's own uninstall entry names its folder; the game rule, not the program rule,
        // decides it.
        paths.RemoveAll(path => gameFolders.Contains(StoragePath.Normalize(path), StringComparer.OrdinalIgnoreCase));
        return new LargeFileBoundaries(paths, games);
    }
    #endregion
}
