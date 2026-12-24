using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What became of an uninstall. Detail holds Windows' reason when it failed.
/// </summary>
public sealed record AppUninstallOutcome(AppUninstallResult Result, string? Detail);
