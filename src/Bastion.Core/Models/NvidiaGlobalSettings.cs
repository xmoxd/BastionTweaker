using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The Nvidia driver's global settings, read without changing them. A setting the global
/// profile does not set has the driver's default.
/// </summary>
public sealed class NvidiaGlobalSettings
{
    #region Properties
    public VerticalSyncMode VerticalSync { get; init; }

    public LowLatencyMode LowLatency { get; init; }

    public PowerManagementMode PowerManagement { get; init; }

    /// <summary>
    /// The frame rate limit; 0 is no limit.
    /// </summary>
    public int MaxFrameRate { get; init; }

    /// <summary>
    /// Whether G-SYNC is turned on globally; null when the driver did not say.
    /// </summary>
    public bool? GSync { get; init; }
    #endregion
}
