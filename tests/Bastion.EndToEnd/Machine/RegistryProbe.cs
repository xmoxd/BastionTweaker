using Microsoft.Win32;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Reads and writes the registry directly, in the 64-bit view unless asked otherwise.
/// HKEY_CURRENT_USER is the signed-in user's, because the runner runs as that user.
/// </summary>
public static class RegistryProbe
{
    #region Static Methods
    public static object? Read(RegistryHive hive, string keyPath, string valueName, RegistryView view = RegistryView.Registry64)
    {
        using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
        using RegistryKey? key = root.OpenSubKey(keyPath);
        return key?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    public static bool KeyExists(RegistryHive hive, string keyPath, RegistryView view = RegistryView.Registry64)
    {
        using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
        using RegistryKey? key = root.OpenSubKey(keyPath);
        return key != null;
    }

    public static bool ValueExists(RegistryHive hive, string keyPath, string valueName, RegistryView view = RegistryView.Registry64)
    {
        using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
        using RegistryKey? key = root.OpenSubKey(keyPath);
        return key != null && key.GetValueNames().Contains(valueName, StringComparer.OrdinalIgnoreCase);
    }

    public static void Write(RegistryHive hive, string keyPath, string valueName, object value, RegistryValueKind kind, RegistryView view = RegistryView.Registry64)
    {
        using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
        using RegistryKey key = root.CreateSubKey(keyPath, true);
        key.SetValue(valueName, value, kind);
    }

    public static void DeleteValue(RegistryHive hive, string keyPath, string valueName, RegistryView view = RegistryView.Registry64)
    {
        using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
        using RegistryKey? key = root.OpenSubKey(keyPath, true);
        key?.DeleteValue(valueName, false);
    }

    public static void DeleteKey(RegistryHive hive, string keyPath, RegistryView view = RegistryView.Registry64)
    {
        using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
        root.DeleteSubKeyTree(keyPath, false);
    }

    public static IReadOnlyList<string> ValueNames(RegistryHive hive, string keyPath, RegistryView view = RegistryView.Registry64)
    {
        using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
        using RegistryKey? key = root.OpenSubKey(keyPath);
        return key?.GetValueNames() ?? [];
    }

    public static IReadOnlyList<string> SubKeyNames(RegistryHive hive, string keyPath, RegistryView view = RegistryView.Registry64)
    {
        using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
        using RegistryKey? key = root.OpenSubKey(keyPath);
        return key?.GetSubKeyNames() ?? [];
    }

    /// <summary>
    /// A value as text for comparing and reporting: numbers in decimal, binary as hex,
    /// several strings joined by a bar, and "(none)" when it is missing.
    /// </summary>
    public static string Show(object? value)
    {
        return value switch
        {
            null => "(none)",
            byte[] bytes => Convert.ToHexString(bytes),
            string[] lines => string.Join('|', lines),
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
        };
    }
    #endregion
}
