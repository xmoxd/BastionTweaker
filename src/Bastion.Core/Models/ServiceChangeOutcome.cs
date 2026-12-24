using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What happened to a service change. Detail is the dependent service's display name
/// when one blocked it, or Windows' message when it failed.
/// </summary>
public sealed record ServiceChangeOutcome(ServiceChangeResult Result, string? Detail);
