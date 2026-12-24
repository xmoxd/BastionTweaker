using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A value a tweak operation reads or writes, as text. Registry values carry their type;
/// the other kinds use <see cref="RegistryValueType.Text"/> with values such as reduced,
/// enabled or disabled.
/// </summary>
public sealed record TweakValue(RegistryValueType Type, string Text);
