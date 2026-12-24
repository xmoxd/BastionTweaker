namespace Bastion.Core.Models;

/// <summary>
/// Whether Windows uses the hibernation file.
/// </summary>
public sealed class HibernationSettings
{
    #region Properties
    /// <summary>
    /// True when hibernation is turned on, which keeps the hibernation file.
    /// </summary>
    public bool HibernationEnabled { get; init; }

    /// <summary>
    /// True when fast startup is turned on; it uses the hibernation file at shutdown.
    /// </summary>
    public bool FastStartupEnabled { get; init; }

    /// <summary>
    /// The hibernation file's size in bytes; 0 when there is none or it cannot be read.
    /// </summary>
    public long FileSize { get; init; }
    #endregion
}
