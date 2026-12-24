using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Asks the .NET tooling where NuGet keeps its packages and caches, so the locations
/// honour NuGet.Config and environment overrides instead of being guessed.
/// </summary>
public interface INuGetLocator
{
    public Task<IReadOnlyList<NuGetCacheLocation>> GetLocationsAsync(CancellationToken cancellationToken);
}
