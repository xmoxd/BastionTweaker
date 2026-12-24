using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Gaming;

/// <summary>
/// The games Bastion recognises: the install folders the launcher sources find (Steam, Epic
/// Games, the Xbox app, and the Uninstall entries of GOG, the EA app, Ubisoft Connect,
/// Battle.net and other game publishers) plus the programs the person added. A folder too
/// broad to be one game's, such as a drive root or Program Files, is never treated as a game.
/// </summary>
public sealed class GameLibrary : IGameLibrary
{
    #region Constants
    private const int MinimumDepth = 2;
    #endregion

    #region Fields
    private readonly IEnumerable<IInstalledGameSource> sources;
    private readonly IStorageLocationsProvider locationsProvider;
    #endregion

    public GameLibrary(IEnumerable<IInstalledGameSource> sources, IStorageLocationsProvider locationsProvider)
    {
        this.sources = sources;
        this.locationsProvider = locationsProvider;
    }

    #region Public Methods
    public IReadOnlyList<RecognizedGame> GetGames(IReadOnlyList<string> addedGames)
    {
        List<RecognizedGame> games = [];
        StorageLocations locations = locationsProvider.GetLocations(new StorageScanRequest());
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (IInstalledGameSource source in sources)
        {
            IReadOnlyList<InstalledGame> found;
            try
            {
                found = source.GetGames(locations);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (InstalledGame game in found)
            {
                string folder = game.InstallPath.TrimEnd('\\');
                if (!IsNarrowEnough(folder) || !seen.Add(folder))
                    continue;
                games.Add(new RecognizedGame { Name = game.Name, Path = folder, Source = game.Source });
            }
        }

        foreach (string program in addedGames)
        {
            if (Path.IsPathFullyQualified(program) && seen.Add(program))
                games.Add(new RecognizedGame { Name = Path.GetFileNameWithoutExtension(program), Path = program, IsAddedByUser = true });
        }

        return games;
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// True when the folder is at least two levels below a drive root and is none of the
    /// folders shared by many programs.
    /// </summary>
    public static bool IsNarrowEnough(string folder)
    {
        if (!Path.IsPathFullyQualified(folder))
            return false;

        string trimmed = folder.TrimEnd('\\');
        string? root = Path.GetPathRoot(trimmed);
        if (root == null)
            return false;

        int depth = trimmed.Substring(root.Length).Split('\\', StringSplitOptions.RemoveEmptyEntries).Length;
        if (depth < MinimumDepth)
            return false;

        string[] shared =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.SystemDirectory
        ];
        if (shared.Any(s => !string.IsNullOrEmpty(s) && string.Equals(s.TrimEnd('\\'), trimmed, StringComparison.OrdinalIgnoreCase)))
            return false;

        // A profile folder, such as C:\Users\alex, holds far more than one game.
        string? profiles = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\'));
        return profiles == null || !string.Equals(Path.GetDirectoryName(trimmed), profiles, StringComparison.OrdinalIgnoreCase);
    }
    #endregion
}
