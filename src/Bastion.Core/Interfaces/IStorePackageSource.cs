using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The Store and sideloaded app packages installed for the current user, without
/// frameworks, resources or packages that are part of Windows.
/// </summary>
public interface IStorePackageSource
{
    public IReadOnlyList<InstalledApp> ReadAll();
}
