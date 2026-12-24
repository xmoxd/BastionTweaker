namespace Bastion.Core.Enums;

/// <summary>
/// Why a recommendation was made. Each reason has its own wording; the catalog's own
/// reasons are its sentences.
/// </summary>
public enum RecommendationReason
{
    /// <summary>
    /// The catalog's sentence for this service or app.
    /// </summary>
    Catalog,

    /// <summary>
    /// The catalog does not know it.
    /// </summary>
    NoInformation,

    /// <summary>
    /// A part of Windows; Bastion does not change it.
    /// </summary>
    WindowsComponent,

    /// <summary>
    /// The hardware it is made for is not in this PC.
    /// </summary>
    HardwareAbsent,

    /// <summary>
    /// A running service depends on it.
    /// </summary>
    NeededByRunningService,

    /// <summary>
    /// Its programs have not run for at least 90 days.
    /// </summary>
    NotUsedRecently,

    /// <summary>
    /// Its programs ran within the last 90 days.
    /// </summary>
    UsedRecently,

    /// <summary>
    /// When its programs last ran cannot be told.
    /// </summary>
    NoUsageInformation
}
