using System.Globalization;

namespace Bastion.Release.Services;

/// <summary>
/// Adds a release to CHANGELOG.md, newest first, under the title. A changelog that does
/// not exist yet starts with the title.
/// </summary>
public static class ChangelogWriter
{
    #region Constants
    public const string Title = "# Changelog";
    private const string Introduction = "All notable changes to Bastion Tweaker. Versions follow Semantic Versioning, and each release lists what is new, improved and fixed.";
    private const string ReleaseHeadingPrefix = "## ";
    #endregion

    #region Public Methods
    /// <summary>
    /// The changelog text with the release inserted above the previous newest release.
    /// </summary>
    public static string AddRelease(string? changelog, string version, DateOnly date, string notes)
    {
        string heading = string.Create(CultureInfo.InvariantCulture, $"{ReleaseHeadingPrefix}{version} - {date:yyyy-MM-dd}");
        string entry = heading + "\n\n" + notes.Trim() + "\n";
        string existing = (changelog ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal);

        if (existing.Trim().Length == 0)
            return Title + "\n\n" + Introduction + "\n\n" + entry;

        int firstRelease = existing.IndexOf("\n" + ReleaseHeadingPrefix, StringComparison.Ordinal);

        if (firstRelease < 0)
            return existing.TrimEnd() + "\n\n" + entry;

        return existing[..(firstRelease + 1)] + entry + "\n" + existing[(firstRelease + 1)..];
    }
    #endregion
}
