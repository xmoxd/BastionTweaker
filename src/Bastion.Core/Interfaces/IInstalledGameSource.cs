using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// One place that knows about installed games, such as a launcher's manifests.
/// </summary>
public interface IInstalledGameSource
{
    public IReadOnlyList<InstalledGame> GetGames(StorageLocations locations);
}
