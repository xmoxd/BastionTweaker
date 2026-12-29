namespace Bastion.Core.Models;

/// <summary>
/// A built-in app package as Windows has it now: installed for one or more accounts,
/// provisioned for new accounts, or both.
/// </summary>
public sealed record BuiltInPackage
{
    #region Properties
    public required string PackageName { get; init; }

    public required string FamilyName { get; init; }

    /// <summary>
    /// The full name of the package removed for every account: the bundle when the app was
    /// installed from one.
    /// </summary>
    public string? FullName { get; init; }

    public string? Publisher { get; init; }

    public string? Version { get; init; }

    public string? InstallLocation { get; init; }

    public long? SizeBytes { get; init; }

    public bool IsInstalled { get; init; }

    public bool IsProvisioned { get; init; }
    #endregion
}
