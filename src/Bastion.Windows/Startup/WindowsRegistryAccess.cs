using System.Globalization;
using System.Security;
using System.Security.AccessControl;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32;

namespace Bastion.Windows.Startup;

/// <summary>
/// The registry in its 64-bit view, so the 32-bit Run key is read by its WOW6432Node
/// path and never redirected. The current user's root is HKEY_USERS\&lt;SID&gt; of the
/// account signed in to the desktop, found from the shell's token, so per-user changes
/// never land in the hive of the administrator who approved the elevation prompt.
/// </summary>
public sealed class WindowsRegistryAccess : IRegistryAccess
{
    #region Constants
    private const char LineSeparator = '\n';
    #endregion

    #region Fields
    private readonly IDesktopUser desktopUser;
    private readonly UserChoiceProtection userChoiceProtection;
    #endregion

    public WindowsRegistryAccess(IDesktopUser desktopUser) : this(desktopUser, new UserChoiceProtection())
    {
    }

    public WindowsRegistryAccess(IDesktopUser desktopUser, UserChoiceProtection userChoiceProtection)
    {
        this.desktopUser = desktopUser;
        this.userChoiceProtection = userChoiceProtection;
    }

    #region Public Methods
    public IReadOnlyList<RegistryStringValue> ReadStrings(RegistryRoot root, string keyPath)
    {
        using RegistryKey? key = OpenKey(root, keyPath, false);

        if (key == null)
            return [];

        List<RegistryStringValue> values = [];

        foreach (string name in key.GetValueNames())
        {
            if (name.Length == 0)
                continue;

            RegistryValueKind kind = key.GetValueKind(name);

            if (kind != RegistryValueKind.String && kind != RegistryValueKind.ExpandString)
                continue;

            if (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string value)
                values.Add(new RegistryStringValue(name, value));
        }

        return values;
    }

    public byte[]? ReadBinary(RegistryRoot root, string keyPath, string valueName)
    {
        using RegistryKey? key = OpenKey(root, keyPath, false);
        return key?.GetValue(valueName) as byte[];
    }

    public void WriteBinary(RegistryRoot root, string keyPath, string valueName, byte[] data)
    {
        Write(root, keyPath, key => key.SetValue(valueName, data, RegistryValueKind.Binary));
    }

    public RegistryValueData? ReadValue(RegistryRoot root, string keyPath, string valueName)
    {
        using RegistryKey? key = OpenKey(root, keyPath, false);

        if (key == null || !key.GetValueNames().Contains(valueName, StringComparer.OrdinalIgnoreCase))
            return null;

        object? value = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);

        return key.GetValueKind(valueName) switch
        {
            RegistryValueKind.DWord when value is int number => new RegistryValueData(RegistryValueType.Dword, unchecked((uint)number).ToString(CultureInfo.InvariantCulture)),
            RegistryValueKind.String when value is string text => new RegistryValueData(RegistryValueType.Text, text),
            RegistryValueKind.MultiString when value is string[] lines => new RegistryValueData(RegistryValueType.MultiString, string.Join(LineSeparator, lines)),
            _ => new RegistryValueData(RegistryValueType.Other, string.Empty)
        };
    }

    public void WriteValue(RegistryRoot root, string keyPath, string valueName, RegistryValueData value)
    {
        (object data, RegistryValueKind kind) = value.Type switch
        {
            RegistryValueType.Dword => ((object)unchecked((int)uint.Parse(value.Text, NumberStyles.None, CultureInfo.InvariantCulture)), RegistryValueKind.DWord),
            RegistryValueType.Text => (value.Text, RegistryValueKind.String),
            RegistryValueType.MultiString => (value.Text.Split(LineSeparator), RegistryValueKind.MultiString),
            _ => throw new ArgumentException("Only DWORD, string and multi-string values are written.", nameof(value))
        };

        Write(root, keyPath, key => key.SetValue(valueName, data, kind));
    }

    /// <summary>
    /// Opens the key, or its nearest existing parent, with the rights a write would need
    /// and closes it again. Without a desktop user a per-user key is reported writable, so
    /// the tweak stays listed and turning it on explains that no one is signed in. A value
    /// the User Choice Protection Driver guards is not writable while the driver runs,
    /// whatever the key's rights say.
    /// </summary>
    public bool CanWrite(RegistryRoot root, string keyPath, string valueName)
    {
        if (userChoiceProtection.Guards(root, keyPath, valueName))
            return false;

        string? sid = root == RegistryRoot.CurrentUser ? desktopUser.Find()?.Sid : null;

        if (root == RegistryRoot.CurrentUser && sid == null)
            return true;

        (RegistryHive hive, string path) = Resolve(root, keyPath, sid);
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        string current = path;
        RegistryRights rights = RegistryRights.SetValue;

        try
        {
            while (current.Length > 0)
            {
                using (RegistryKey? key = baseKey.OpenSubKey(current, RegistryKeyPermissionCheck.ReadWriteSubTree, rights))
                {
                    if (key != null)
                        return true;
                }

                int separator = current.LastIndexOf('\\');
                current = separator < 0 ? string.Empty : current[..separator];
                rights = RegistryRights.CreateSubKey;
            }

            return true;
        }
        catch (SecurityException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void DeleteValue(RegistryRoot root, string keyPath, string valueName)
    {
        try
        {
            using RegistryKey? key = OpenKey(root, keyPath, true);
            key?.DeleteValue(valueName, false);
        }
        catch (SecurityException exception)
        {
            throw new UnauthorizedAccessException(exception.Message, exception);
        }
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Reading the current user's keys without a desktop user finds nothing.
    /// </summary>
    private RegistryKey? OpenKey(RegistryRoot root, string keyPath, bool writable)
    {
        string? sid = root == RegistryRoot.CurrentUser ? desktopUser.Find()?.Sid : null;

        if (root == RegistryRoot.CurrentUser && sid == null && !writable)
            return null;

        (RegistryHive hive, string path) = Resolve(root, keyPath, sid);
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        return baseKey.OpenSubKey(path, writable);
    }

    private void Write(RegistryRoot root, string keyPath, Action<RegistryKey> write)
    {
        try
        {
            (RegistryHive hive, string path) = Resolve(root, keyPath, desktopUser.Find()?.Sid);
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using RegistryKey key = baseKey.CreateSubKey(path, true);
            write(key);
        }
        catch (SecurityException exception)
        {
            throw new UnauthorizedAccessException(exception.Message, exception);
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Where a key lives: the current user's keys are under HKEY_USERS\&lt;desktop SID&gt;.
    /// Without a desktop user there is no current user to change, so it throws.
    /// </summary>
    public static (RegistryHive Hive, string Path) Resolve(RegistryRoot root, string keyPath, string? desktopSid)
    {
        if (root == RegistryRoot.LocalMachine)
            return (RegistryHive.LocalMachine, keyPath);

        if (string.IsNullOrEmpty(desktopSid) || !desktopSid.StartsWith("S-1-", StringComparison.Ordinal) || desktopSid.Contains('\\', StringComparison.Ordinal))
            throw new UnauthorizedAccessException("No account is signed in to the desktop, so there are no per-user settings to change.");

        return (RegistryHive.Users, desktopSid + "\\" + keyPath);
    }
    #endregion
}
