using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What happened to one app Bastion was asked to remove.
/// </summary>
/// <param name="PackageName">The package name.</param>
/// <param name="Name">The product name.</param>
/// <param name="Result">Removed, still present or failed.</param>
/// <param name="Detail">Windows' own reason when it failed.</param>
public sealed record BuiltInRemovalOutcome(string PackageName, string Name, BuiltInRemovalResult Result, string? Detail);
