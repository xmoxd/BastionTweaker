using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The registry reads and writes startup entries and tweaks need, in the 64-bit view.
/// <see cref="RegistryRoot.CurrentUser"/> is the hive of the account signed in to the
/// desktop, which is not always the account Bastion runs as.
/// </summary>
public interface IRegistryAccess
{
    /// <summary>
    /// The key's string values, with environment variables left as written. A missing key
    /// has none.
    /// </summary>
    public IReadOnlyList<RegistryStringValue> ReadStrings(RegistryRoot root, string keyPath);

    public byte[]? ReadBinary(RegistryRoot root, string keyPath, string valueName);

    /// <summary>
    /// Writes a binary value, creating the key when needed. Throws
    /// <see cref="UnauthorizedAccessException"/> without the rights to write.
    /// </summary>
    public void WriteBinary(RegistryRoot root, string keyPath, string valueName, byte[] data);

    /// <summary>
    /// A DWORD, string or multi-string value as text; another type reads as
    /// <see cref="RegistryValueType.Other"/>. Null when the key or value is missing.
    /// </summary>
    public RegistryValueData? ReadValue(RegistryRoot root, string keyPath, string valueName);

    /// <summary>
    /// Writes a DWORD, string or multi-string value, creating the key when needed.
    /// </summary>
    public void WriteValue(RegistryRoot root, string keyPath, string valueName, RegistryValueData value);

    /// <summary>
    /// True when Bastion may set the value in the key, or create the key under its nearest
    /// existing parent. Nothing is changed: the key is only opened for writing. A key Windows
    /// locks against administrators answers false, and so does a value a Windows driver
    /// refuses to let any other program write.
    /// </summary>
    public bool CanWrite(RegistryRoot root, string keyPath, string valueName);

    /// <summary>
    /// Removes a value; a missing key or value is left as it is.
    /// </summary>
    public void DeleteValue(RegistryRoot root, string keyPath, string valueName);
}
