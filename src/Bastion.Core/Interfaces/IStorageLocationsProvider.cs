using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Resolves where the storage detectors look on this machine.
/// </summary>
public interface IStorageLocationsProvider
{
    /// <summary>
    /// Returns the locations for one scan, taking the request's choices into account.
    /// </summary>
    public StorageLocations GetLocations(StorageScanRequest request);
}
