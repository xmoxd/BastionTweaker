namespace Bastion.Core.Models;

/// <summary>
/// Choices the caller makes for one storage scan.
/// </summary>
public sealed class StorageScanRequest
{
    #region Properties
    /// <summary>
    /// Folders searched for build output. When empty, each user profile's "source"
    /// folder is used.
    /// </summary>
    public IReadOnlyList<string> BuildRoots { get; init; } = [];

    /// <summary>
    /// Paths left out of the scan: a finding that is, or lies inside, one of them is not
    /// reported, and a clean plan holds nothing that overlaps one.
    /// </summary>
    public IReadOnlyList<string> Exclusions { get; init; } = [];

    /// <summary>
    /// Whether a clean plan includes the component store's standard cleanup. It is off
    /// unless the person asks for it, because it cannot be stopped once started.
    /// </summary>
    public bool IncludeComponentStoreCleanup { get; init; }

    /// <summary>
    /// Whether the scan runs the component store analysis. DISM takes about ten minutes
    /// for it, so it is off unless the caller asks: the app measures only when the person
    /// presses Measure, and an automatic scan never does.
    /// </summary>
    public bool MeasureComponentStore { get; init; }

    /// <summary>
    /// When true, a plan also holds the review items a person may choose in Full or Custom
    /// mode: NuGet package versions and build output without restore evidence. The app's scan
    /// asks for them; "clean storage --plan" never does.
    /// </summary>
    public bool IncludeReviewCandidates { get; init; }
    #endregion
}
