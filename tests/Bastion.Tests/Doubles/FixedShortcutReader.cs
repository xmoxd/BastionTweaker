using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Resolves the shortcuts a test lists by file name.
/// </summary>
public sealed class FixedShortcutReader : IShortcutReader
{
    #region Properties
    public Dictionary<string, ShortcutTarget> Targets { get; } = new Dictionary<string, ShortcutTarget>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Public Methods
    public ShortcutTarget? Read(string shortcutPath)
    {
        return Targets.GetValueOrDefault(Path.GetFileName(shortcutPath));
    }
    #endregion
}
