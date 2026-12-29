using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What happened when Bastion tried to bring a removed app back.
/// </summary>
/// <param name="Result">Restored, files gone or failed.</param>
/// <param name="StoreLink">The Microsoft Store page to install it from when its files are gone.</param>
/// <param name="Detail">Windows' own reason when it failed.</param>
public sealed record BuiltInRestoreOutcome(BuiltInRestoreResult Result, string? StoreLink, string? Detail);
