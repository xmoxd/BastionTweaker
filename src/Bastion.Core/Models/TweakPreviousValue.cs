using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What one operation of a tweak found before Bastion changed it, by the operation's
/// position in the catalog. It never names a registry key, task or feature: those come
/// from the catalog again at undo time.
/// </summary>
public sealed class TweakPreviousValue
{
    #region Properties
    public int Index { get; init; }

    /// <summary>
    /// The registry value did not exist.
    /// </summary>
    public bool Missing { get; init; }

    public RegistryValueType Type { get; init; }

    public string Text { get; init; } = string.Empty;
    #endregion
}
