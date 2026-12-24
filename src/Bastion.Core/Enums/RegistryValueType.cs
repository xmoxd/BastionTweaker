namespace Bastion.Core.Enums;

/// <summary>
/// The registry value types tweaks read and write. Text is a REG_SZ string. Any other type reads as Other and is
/// never written.
/// </summary>
public enum RegistryValueType
{
    Dword,

    Text,

    MultiString,

    Other
}
