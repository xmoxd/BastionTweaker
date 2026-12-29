namespace Bastion.Core.Models;

/// <summary>
/// The latest release on GitHub as the update check reads it, with the setup program for
/// this PC: where to download it, how big it is and the SHA-256 fingerprint GitHub
/// published for it.
/// </summary>
public sealed record ReleaseInfo
{
    #region Properties
    public Version Version { get; init; } = new Version(0, 0, 0);

    public DateTimeOffset PublishedAt { get; init; }

    public string PageUrl { get; init; } = string.Empty;

    /// <summary>
    /// The first plain sentence of the release notes, such as "Folders in the vault, backup
    /// codes and a tray icon."; empty when the notes start with a list.
    /// </summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>
    /// The first points of the release notes' list, as plain text.
    /// </summary>
    public IReadOnlyList<string> Highlights { get; init; } = [];

    public string AssetName { get; init; } = string.Empty;

    public string DownloadUrl { get; init; } = string.Empty;

    public long Size { get; init; }

    /// <summary>
    /// The SHA-256 fingerprint in lower-case hexadecimal; empty when GitHub gave none.
    /// </summary>
    public string Sha256 { get; init; } = string.Empty;
    #endregion
}
