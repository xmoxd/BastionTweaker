namespace Bastion.Core.Models;

/// <summary>
/// One NuGet folder as the .NET tooling names it.
/// </summary>
public sealed class NuGetCacheLocation
{
    #region Properties
    /// <summary>
    /// The tooling's name for the folder: global-packages, http-cache, temp or plugins-cache.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Full path of the folder.
    /// </summary>
    public required string Path { get; init; }
    #endregion
}
