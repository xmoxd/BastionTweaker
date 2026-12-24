namespace Bastion.Core.Models;

/// <summary>
/// One page file with its configured size and how much of it is used. Sizes are in bytes.
/// </summary>
public sealed class PageFileUsage
{
    #region Properties
    public required string Path { get; init; }

    /// <summary>
    /// The size Windows has allocated for the page file.
    /// </summary>
    public long AllocatedSize { get; init; }

    /// <summary>
    /// How much of the page file is in use now.
    /// </summary>
    public long CurrentUsage { get; init; }

    /// <summary>
    /// The most that has been in use since Windows started.
    /// </summary>
    public long PeakUsage { get; init; }
    #endregion
}
