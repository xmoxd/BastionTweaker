using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A refusal and, where it helps, what it is about: a folder or a program name.
/// </summary>
public sealed record UnlockRefusal(UnlockRefusalReason Reason, string? Detail);
