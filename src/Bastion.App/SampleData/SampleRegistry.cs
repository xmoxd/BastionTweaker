using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The registry of the fictional PC, held in memory: tweaks read and write here and
/// nothing reaches the real registry.
/// </summary>
public sealed class SampleRegistry : IRegistryAccess
{
    #region Fields
    private readonly Lock gate = new Lock();
    private Dictionary<string, RegistryValueData> values = new Dictionary<string, RegistryValueData>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> binaries = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
    #endregion

    public SampleRegistry()
    {
        WriteValue(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", new RegistryValueData(RegistryValueType.Dword, "1"));
        WriteValue(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", new RegistryValueData(RegistryValueType.Dword, "3"));
        WriteValue(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles", new RegistryValueData(RegistryValueType.MultiString, @"?:\pagefile.sys"));
    }

    #region Public Methods
    public IReadOnlyList<RegistryStringValue> ReadStrings(RegistryRoot root, string keyPath)
    {
        return [];
    }

    public byte[]? ReadBinary(RegistryRoot root, string keyPath, string valueName)
    {
        lock (gate)
        {
            return binaries.TryGetValue(Join(root, keyPath, valueName), out byte[]? data) ? data : null;
        }
    }

    public void WriteBinary(RegistryRoot root, string keyPath, string valueName, byte[] data)
    {
        lock (gate)
        {
            binaries[Join(root, keyPath, valueName)] = data;
        }
    }

    public RegistryValueData? ReadValue(RegistryRoot root, string keyPath, string valueName)
    {
        lock (gate)
        {
            return values.TryGetValue(Join(root, keyPath, valueName), out RegistryValueData? value) ? value : null;
        }
    }

    public void WriteValue(RegistryRoot root, string keyPath, string valueName, RegistryValueData value)
    {
        lock (gate)
        {
            values[Join(root, keyPath, valueName)] = value;
        }
    }

    public bool CanWrite(RegistryRoot root, string keyPath, string valueName)
    {
        return true;
    }

    public void DeleteValue(RegistryRoot root, string keyPath, string valueName)
    {
        lock (gate)
        {
            values.Remove(Join(root, keyPath, valueName));
        }
    }

    /// <summary>
    /// A copy of every value, so the sample can play Windows putting settings back.
    /// </summary>
    public Dictionary<string, RegistryValueData> Capture()
    {
        lock (gate)
        {
            return new Dictionary<string, RegistryValueData>(values, StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Restore(Dictionary<string, RegistryValueData> captured)
    {
        lock (gate)
        {
            values = new Dictionary<string, RegistryValueData>(captured, StringComparer.OrdinalIgnoreCase);
        }
    }
    #endregion

    #region Static Methods
    private static string Join(RegistryRoot root, string keyPath, string valueName)
    {
        return root + "\\" + keyPath + "\\" + valueName;
    }
    #endregion
}
