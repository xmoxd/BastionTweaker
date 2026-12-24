using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What Bastion read about the graphics hardware and settings. Reading changes nothing.
/// </summary>
public sealed class GraphicsInventory
{
    #region Properties
    public List<GraphicsCard> Cards { get; init; } = [];

    public List<DisplayInfo> Displays { get; init; } = [];

    public WindowsGraphicsSettings Windows { get; init; } = new WindowsGraphicsSettings();

    public NvidiaSettingsState NvidiaState { get; init; }

    public NvidiaGlobalSettings? Nvidia { get; init; }

    public bool NvidiaAppInstalled { get; init; }
    #endregion
}
