using System.Text.Json;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Lists Epic Games Launcher installs from its *.item manifests, which are JSON files
/// holding DisplayName and InstallLocation.
/// </summary>
public sealed class EpicGameSource : IInstalledGameSource
{
    #region Constants
    private const string SourceName = "Epic Games";
    private const string ManifestPattern = "*.item";
    private const string DisplayNameProperty = "DisplayName";
    private const string InstallLocationProperty = "InstallLocation";
    #endregion

    #region Public Methods
    public IReadOnlyList<InstalledGame> GetGames(StorageLocations locations)
    {
        List<InstalledGame> games = [];

        foreach (string manifest in locations.EpicManifestFolders.SelectMany(folder => FolderListing.ListFiles(folder, ManifestPattern)))
        {
            InstalledGame? game = ReadManifest(manifest);

            if (game != null)
                games.Add(game);
        }

        return games;
    }
    #endregion

    #region Static Methods
    private static InstalledGame? ReadManifest(string manifestPath)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(manifestPath));
            JsonElement root = document.RootElement;

            if (!root.TryGetProperty(InstallLocationProperty, out JsonElement location) || location.ValueKind != JsonValueKind.String)
                return null;

            string installPath = location.GetString() ?? string.Empty;
            string name = root.TryGetProperty(DisplayNameProperty, out JsonElement displayName) && displayName.ValueKind == JsonValueKind.String ? displayName.GetString() ?? installPath : installPath;
            return new InstalledGame { Name = name, InstallPath = installPath, Source = SourceName };
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
    #endregion
}
