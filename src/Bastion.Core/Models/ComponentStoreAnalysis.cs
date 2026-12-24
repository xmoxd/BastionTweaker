namespace Bastion.Core.Models;

/// <summary>
/// The figures DISM reports for the Windows component store. Sizes are in bytes.
/// </summary>
public sealed class ComponentStoreAnalysis
{
    #region Properties
    /// <summary>
    /// The size File Explorer shows, which counts files shared with Windows in full.
    /// </summary>
    public long ExplorerReportedSize { get; init; }

    /// <summary>
    /// The space the component store really takes.
    /// </summary>
    public long ActualSize { get; init; }

    /// <summary>
    /// Files hard-linked into the rest of Windows; they take no extra space.
    /// </summary>
    public long SharedWithWindows { get; init; }

    /// <summary>
    /// Superseded components kept for uninstalling updates, and files of disabled features.
    /// </summary>
    public long BackupsAndDisabledFeatures { get; init; }

    /// <summary>
    /// Cache and temporary data used by servicing.
    /// </summary>
    public long CacheAndTemporaryData { get; init; }

    /// <summary>
    /// When component cleanup last ran, if DISM reported it.
    /// </summary>
    public DateTimeOffset? LastCleanup { get; init; }

    /// <summary>
    /// Number of packages component cleanup could remove.
    /// </summary>
    public int ReclaimablePackages { get; init; }

    /// <summary>
    /// True when DISM recommends running component cleanup.
    /// </summary>
    public bool CleanupRecommended { get; init; }
    #endregion
}
