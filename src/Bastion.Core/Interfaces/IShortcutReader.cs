using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

public interface IShortcutReader
{
    /// <summary>
    /// The program a .lnk shortcut points to and its arguments, or null when it cannot be
    /// read.
    /// </summary>
    public ShortcutTarget? Read(string shortcutPath);
}
