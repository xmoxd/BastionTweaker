using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A display that is turned on, with its current and highest refresh rate at the current
/// resolution and what it reports about variable refresh and HDR.
/// </summary>
public sealed class DisplayInfo
{
    #region Properties
    public required string Name { get; init; }

    public bool IsPrimary { get; init; }

    public bool IsBuiltIn { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public int RefreshHz { get; init; }

    public int HighestRefreshHz { get; init; }

    public VariableRefreshSupport VariableRefresh { get; init; }

    public int? VariableRefreshMinimumHz { get; init; }

    public int? VariableRefreshMaximumHz { get; init; }

    public bool? HdrSupported { get; init; }

    public bool? HdrOn { get; init; }
    #endregion
}
