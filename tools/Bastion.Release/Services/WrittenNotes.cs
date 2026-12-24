using Bastion.Release.Models;

namespace Bastion.Release.Services;

/// <summary>
/// Release notes written by hand for one version, in docs/release-notes/X.Y.Z.md. When the
/// file exists, the release uses it instead of the notes built from the commits, and a first
/// release needs no feature or fix commit: the written notes are reason enough to release.
/// </summary>
public static class WrittenNotes
{
    #region Constants
    private const string Folder = "docs/release-notes";
    private const string Extension = ".md";
    #endregion

    #region Public Methods
    /// <summary>
    /// The notes file's path relative to the repository, with forward slashes.
    /// </summary>
    public static string RelativePath(SemanticVersion version)
    {
        return Folder + "/" + version + Extension;
    }

    /// <summary>
    /// The written notes with Unix line endings and one final line break, or null when the
    /// file is missing or holds nothing but white space.
    /// </summary>
    public static string? Read(string repository, SemanticVersion version)
    {
        string path = Path.Join(repository, RelativePath(version));

        if (!File.Exists(path))
            return null;

        string notes = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        return notes.Length == 0 ? null : notes + "\n";
    }
    #endregion
}
