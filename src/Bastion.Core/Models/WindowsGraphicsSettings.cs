namespace Bastion.Core.Models;

/// <summary>
/// Windows' own graphics settings. Null means Windows does not offer the setting here or it
/// could not be read.
/// </summary>
public sealed class WindowsGraphicsSettings
{
    #region Properties
    public bool? HardwareScheduling { get; init; }

    public bool? VariableRefresh { get; init; }

    public bool? WindowedOptimizations { get; init; }

    public bool? GameMode { get; init; }
    #endregion
}
