using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The Uninstall keys of the registry: for every user in the 64-bit and 32-bit views,
/// and for the current user.
/// </summary>
public interface IUninstallRegistry
{
    public IReadOnlyList<UninstallEntry> ReadAll();
}
