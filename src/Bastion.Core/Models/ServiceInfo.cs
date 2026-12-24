using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One installed service as Windows reports it.
/// </summary>
public sealed record ServiceInfo
{
    #region Properties
    /// <summary>
    /// The service name, such as "Spooler". It never changes and identifies the service.
    /// </summary>
    public required string Name { get; init; }

    public required string DisplayName { get; init; }

    public string? Description { get; init; }

    /// <summary>
    /// The company in the version resource of the service's program, when it has one.
    /// </summary>
    public string? Publisher { get; init; }

    public string? ExecutablePath { get; init; }

    public ServiceStartType StartType { get; init; }

    public ServiceState State { get; init; }

    /// <summary>
    /// A service that is part of Windows: Microsoft's own program in the Windows folder.
    /// Bastion shows these but never changes them.
    /// </summary>
    public bool IsWindowsService { get; init; }

    /// <summary>
    /// The services this one needs, by service name.
    /// </summary>
    public IReadOnlyList<string> DependsOn { get; init; } = [];

    /// <summary>
    /// The services that need this one, by service name.
    /// </summary>
    public IReadOnlyList<string> Dependents { get; init; } = [];
    #endregion
}
