using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A tweak and how it stands on this PC.
/// </summary>
public sealed record TweakStatus(TweakDefinition Definition, TweakState State);
