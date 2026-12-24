using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// An in-memory registry. Writes under a root can be refused, as Windows refuses HKLM
/// writes without administrator rights.
/// </summary>
public sealed class FakeRegistry : IRegistryAccess
{
    #region Fields
    private readonly Dictionary<string, Dictionary<string, object>> keys = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Properties
    public HashSet<RegistryRoot> RefusedRoots { get; } = [];

    /// <summary>
    /// Keys <see cref="CanWrite"/> reports as locked, the way Windows locks some policy keys.
    /// </summary>
    public HashSet<string> UnwritableKeys { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public int WriteCount { get; private set; }
    #endregion

    #region Public Methods
    public void ResetWriteCount()
    {
        WriteCount = 0;
    }

    public void SetString(RegistryRoot root, string keyPath, string name, string value)
    {
        GetKey(root, keyPath)[name] = value;
    }

    public IReadOnlyList<RegistryStringValue> ReadStrings(RegistryRoot root, string keyPath)
    {
        if (!keys.TryGetValue(Join(root, keyPath), out Dictionary<string, object>? values))
            return [];

        return values.Where(pair => pair.Value is string).Select(pair => new RegistryStringValue(pair.Key, (string)pair.Value)).ToList();
    }

    public byte[]? ReadBinary(RegistryRoot root, string keyPath, string valueName)
    {
        return keys.TryGetValue(Join(root, keyPath), out Dictionary<string, object>? values) && values.TryGetValue(valueName, out object? value) ? value as byte[] : null;
    }

    public void WriteBinary(RegistryRoot root, string keyPath, string valueName, byte[] data)
    {
        if (RefusedRoots.Contains(root))
            throw new UnauthorizedAccessException($"Access to {root} is denied.");

        WriteCount++;
        GetKey(root, keyPath)[valueName] = data.ToArray();
    }

    public void SetValue(RegistryRoot root, string keyPath, string name, RegistryValueData value)
    {
        GetKey(root, keyPath)[name] = value;
    }

    public RegistryValueData? ReadValue(RegistryRoot root, string keyPath, string valueName)
    {
        if (!keys.TryGetValue(Join(root, keyPath), out Dictionary<string, object>? values) || !values.TryGetValue(valueName, out object? value))
            return null;

        return value switch
        {
            RegistryValueData data => data,
            string text => new RegistryValueData(RegistryValueType.Text, text),
            _ => new RegistryValueData(RegistryValueType.Other, string.Empty)
        };
    }

    public void WriteValue(RegistryRoot root, string keyPath, string valueName, RegistryValueData value)
    {
        if (RefusedRoots.Contains(root))
            throw new UnauthorizedAccessException($"Access to {root} is denied.");

        WriteCount++;
        GetKey(root, keyPath)[valueName] = value;
    }

    public bool CanWrite(RegistryRoot root, string keyPath, string valueName)
    {
        return !UnwritableKeys.Contains(keyPath);
    }

    public void DeleteValue(RegistryRoot root, string keyPath, string valueName)
    {
        if (RefusedRoots.Contains(root))
            throw new UnauthorizedAccessException($"Access to {root} is denied.");

        WriteCount++;

        if (keys.TryGetValue(Join(root, keyPath), out Dictionary<string, object>? values))
            values.Remove(valueName);
    }
    #endregion

    #region Private Methods
    private Dictionary<string, object> GetKey(RegistryRoot root, string keyPath)
    {
        string name = Join(root, keyPath);

        if (!keys.TryGetValue(name, out Dictionary<string, object>? values))
        {
            values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            keys[name] = values;
        }

        return values;
    }
    #endregion

    #region Static Methods
    private static string Join(RegistryRoot root, string keyPath)
    {
        return $@"{root}\{keyPath}";
    }
    #endregion
}
