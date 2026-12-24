using System.Runtime.InteropServices;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Startup;

/// <summary>
/// Reads what a .lnk shortcut runs through the Windows Script Host shell object.
/// </summary>
public sealed class ShellShortcutReader : IShortcutReader
{
    #region Constants
    private const string ProgId = "WScript.Shell";
    #endregion

    #region Public Methods
    public ShortcutTarget? Read(string shortcutPath)
    {
        try
        {
            Type? type = Type.GetTypeFromProgID(ProgId);

            if (type == null)
                return null;

            dynamic shell = Activator.CreateInstance(type)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            string target = shortcut.TargetPath;
            string arguments = shortcut.Arguments ?? string.Empty;
            return string.IsNullOrWhiteSpace(target) ? null : new ShortcutTarget(target, arguments.Trim());
        }
        catch (COMException)
        {
            return null;
        }
    }
    #endregion
}
