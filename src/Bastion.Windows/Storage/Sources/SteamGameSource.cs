using System.Text.RegularExpressions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Lists Steam games from the libraries in steamapps\libraryfolders.vdf and the
/// appmanifest_*.acf file Steam keeps for each installed game.
/// </summary>
public sealed partial class SteamGameSource : IInstalledGameSource
{
    #region Constants
    private const string SourceName = "Steam";
    private const string SteamAppsFolderName = "steamapps";
    private const string CommonFolderName = "common";
    private const string LibraryFoldersFileName = "libraryfolders.vdf";
    private const string ManifestPattern = "appmanifest_*.acf";
    private const string PathKey = "path";
    private const string NameKey = "name";
    private const string InstallFolderKey = "installdir";
    #endregion

    #region Public Methods
    public IReadOnlyList<InstalledGame> GetGames(StorageLocations locations)
    {
        List<InstalledGame> games = [];

        foreach (string library in FindLibraries(locations.SteamRoots))
        {
            string steamApps = Path.Join(library, SteamAppsFolderName);

            foreach (string manifest in FolderListing.ListFiles(steamApps, ManifestPattern))
            {
                Dictionary<string, string> values = ReadValues(manifest);

                if (!values.TryGetValue(InstallFolderKey, out string? installFolder) || string.IsNullOrWhiteSpace(installFolder))
                    continue;

                string name = values.TryGetValue(NameKey, out string? gameName) ? gameName : installFolder;
                games.Add(new InstalledGame { Name = name, InstallPath = Path.Join(steamApps, CommonFolderName, installFolder), Source = SourceName });
            }
        }

        return games;
    }
    #endregion

    #region Static Methods
    private static List<string> FindLibraries(IEnumerable<string> steamRoots)
    {
        List<string> libraries = [];

        foreach (string steamRoot in steamRoots)
        {
            libraries.Add(steamRoot);
            string libraryFile = Path.Join(steamRoot, SteamAppsFolderName, LibraryFoldersFileName);

            foreach (Match match in KeyValuePattern().Matches(string.Join('\n', FolderListing.ReadLines(libraryFile))))
            {
                if (string.Equals(match.Groups["key"].Value, PathKey, StringComparison.OrdinalIgnoreCase))
                    libraries.Add(Unescape(match.Groups["value"].Value));
            }
        }

        return libraries.Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Reads the "key" "value" pairs of a Valve key-values file, first occurrence winning.
    /// </summary>
    private static Dictionary<string, string> ReadValues(string filePath)
    {
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in KeyValuePattern().Matches(string.Join('\n', FolderListing.ReadLines(filePath))))
        {
            values.TryAdd(match.Groups["key"].Value, Unescape(match.Groups["value"].Value));
        }

        return values;
    }

    private static string Unescape(string value)
    {
        return value.Replace(@"\\", @"\", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"""(?<key>[^""]+)""\s+""(?<value>(?:[^""\\]|\\.)*)""", RegexOptions.CultureInvariant)]
    private static partial Regex KeyValuePattern();
    #endregion
}
