using Microsoft.Win32;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// One setting a tweak changes: a registry value, or for kind "powerSetting" the power
/// setting named in Target.
/// </summary>
public sealed record TweakOperation(string Kind, RegistryHive Hive, string Target, string ValueName, string? ValueType, string Applied, string? Default);
