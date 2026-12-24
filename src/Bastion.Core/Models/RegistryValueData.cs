using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A registry value as text: a DWORD in decimal, a string as written, a multi-string with
/// its lines joined by a line feed.
/// </summary>
public sealed record RegistryValueData(RegistryValueType Type, string Text);
