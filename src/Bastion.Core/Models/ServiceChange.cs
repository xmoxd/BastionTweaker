using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One journaled change to a service: a new start type, a start or a stop. Each records
/// how the service was before, so it can be undone.
/// </summary>
public sealed class ServiceChange
{
    #region Properties
    public required string Id { get; init; }

    public required string ServiceName { get; init; }

    public required string DisplayName { get; init; }

    public ServiceChangeKind Kind { get; init; }

    public ServiceStartType WasStartType { get; init; }

    public ServiceStartType StartType { get; init; }

    public bool WasRunning { get; init; }

    public bool IsRunning { get; init; }

    public DateTimeOffset ChangedAt { get; init; }

    /// <summary>
    /// The change this one reversed, when it was an undo.
    /// </summary>
    public string? RevertsChangeId { get; init; }
    #endregion
}
