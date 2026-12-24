using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Reports NuGet folders chosen by a test instead of asking the .NET tooling.
/// </summary>
public sealed class FixedNuGetLocator : INuGetLocator
{
    #region Fields
    private readonly IReadOnlyList<NuGetCacheLocation> locations;
    #endregion

    public FixedNuGetLocator(IReadOnlyList<NuGetCacheLocation> locations)
    {
        this.locations = locations;
    }

    #region Public Methods
    public Task<IReadOnlyList<NuGetCacheLocation>> GetLocationsAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(locations);
    }
    #endregion
}
