using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// How an Unlock action went: the result, the refusal when there was one, or what went wrong.
/// </summary>
public sealed record UnlockOutcome(UnlockActionResult Result, UnlockRefusal? Refusal, string? Detail);
