using Microsoft.Win32;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Reads single registry values, returning null instead of throwing when a key or value
/// is missing or cannot be read.
/// </summary>
internal static class RegistryValues
{
    #region Static Methods
    public static string? ReadString(RegistryHive hive, RegistryView view, string subKeyPath, string valueName)
    {
        object? value = ReadValue(hive, view, subKeyPath, valueName);
        return value == null ? null : Environment.ExpandEnvironmentVariables(value.ToString() ?? string.Empty);
    }

    public static int? ReadInt(RegistryHive hive, RegistryView view, string subKeyPath, string valueName)
    {
        object? value = ReadValue(hive, view, subKeyPath, valueName);
        return value is int number ? number : null;
    }

    private static object? ReadValue(RegistryHive hive, RegistryView view, string subKeyPath, string valueName)
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
            using RegistryKey? key = baseKey.OpenSubKey(subKeyPath);
            return key?.GetValue(valueName);
        }
        catch (System.Security.SecurityException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }
    #endregion
}
