using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Lists games the Xbox app installed: each folder in an XboxGames root is one game.
/// </summary>
public sealed class XboxGameSource : IInstalledGameSource
{
    #region Constants
    private const string SourceName = "Xbox";
    private const string SaveFolderName = "GameSave";
    #endregion

    #region Public Methods
    public IReadOnlyList<InstalledGame> GetGames(StorageLocations locations)
    {
        return locations.XboxGamesRoots
            .SelectMany(root => FolderListing.ListFolders(root, "*"))
            .Where(folder => !string.Equals(Path.GetFileName(folder), SaveFolderName, StringComparison.OrdinalIgnoreCase))
            .Select(folder => new InstalledGame { Name = Path.GetFileName(folder), InstallPath = folder, Source = SourceName })
            .ToList();
    }
    #endregion
}
