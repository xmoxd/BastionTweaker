using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Returns locations prepared by a test, so every detector looks inside a fixture.
/// Build roots named in the request replace the prepared ones, as on a real machine.
/// </summary>
public sealed class FixedLocationsProvider : IStorageLocationsProvider
{
    #region Fields
    private readonly StorageLocations locations;
    #endregion

    public FixedLocationsProvider(StorageLocations locations)
    {
        this.locations = locations;
    }

    #region Public Methods
    public StorageLocations GetLocations(StorageScanRequest request)
    {
        if (request.BuildRoots.Count == 0)
            return locations;

        return locations with { BuildRoots = request.BuildRoots };
    }
    #endregion
}
