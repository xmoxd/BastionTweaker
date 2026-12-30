namespace Bastion.Core.Models;

/// <summary>
/// One browser profile folder whose cache folders a clean may empty.
/// </summary>
public sealed class BrowserProfile
{
    #region Properties
    /// <summary>
    /// The browser's name, such as "Microsoft Edge".
    /// </summary>
    public required string BrowserName { get; init; }

    /// <summary>
    /// The browser's process name, such as "msedge".
    /// </summary>
    public required string ProcessName { get; init; }

    /// <summary>
    /// The profile folder, such as ...\User Data\Default.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// The names of the cache folders inside the profile, and nothing else.
    /// </summary>
    public required IReadOnlyList<string> CacheFolderNames { get; init; }
    #endregion
}
