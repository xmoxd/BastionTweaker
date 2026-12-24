using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Supplies the tweak catalog. The built-in source reads the JSON definitions that
/// ship with Bastion; other sources can be added without touching the app.
/// </summary>
public interface ICatalogSource
{
    /// <summary>
    /// Loads and returns the complete catalog. Throws when the definitions are
    /// missing or malformed, so a broken catalog never reaches the user silently.
    /// </summary>
    public Task<TweakCatalog> LoadAsync(CancellationToken cancellationToken);
}
