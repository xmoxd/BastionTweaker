using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Models;

namespace Bastion.Windows.Updates;

/// <summary>
/// Reads GitHub's answer for the latest release: the version from the tag, the notes'
/// first sentence and points, and the setup program for this PC with the SHA-256
/// fingerprint GitHub published for it.
///
/// Only a setup program downloaded from Bastion's own repository is accepted; a release
/// whose link points anywhere else is refused.
/// </summary>
public static partial class GitHubReleaseParser
{
    #region Constants
    public const string DownloadPrefix = "https://github.com/xmoxd/BastionTweaker/releases/download/";
    public const string PagePrefix = "https://github.com/xmoxd/BastionTweaker/releases/";
    private const string DigestPrefix = "sha256:";
    private const string ProductName = "Bastion Tweaker ";
    private const int HighlightCount = 5;
    private const int Sha256Length = 64;
    #endregion

    #region Static Methods
    /// <summary>
    /// The release, or null when it has no setup program for this processor. Throws
    /// <see cref="UpdateException"/> when the answer is not a release Bastion can use.
    /// </summary>
    public static ReleaseInfo? Parse(string json, string architecture)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return Read(document.RootElement, architecture);
        }
        catch (JsonException exception)
        {
            throw new UpdateException(UpdateProblem.BadRelease, exception.Message, exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new UpdateException(UpdateProblem.BadRelease, exception.Message, exception);
        }
    }

    /// <summary>
    /// The setup program's file name for a version and processor, as the release build
    /// names it: BastionTweaker-0.7.0-setup-x64.exe.
    /// </summary>
    public static string SetupName(string version, string architecture)
    {
        return string.Create(CultureInfo.InvariantCulture, $"BastionTweaker-{version}-setup-{architecture}.exe");
    }

    private static ReleaseInfo? Read(JsonElement root, string architecture)
    {
        if (root.TryGetProperty("draft", out JsonElement draft) && draft.ValueKind == JsonValueKind.True)
            return null;

        if (root.TryGetProperty("prerelease", out JsonElement prerelease) && prerelease.ValueKind == JsonValueKind.True)
            return null;

        string tag = ReadString(root, "tag_name");
        string versionText = tag.StartsWith('v') || tag.StartsWith('V') ? tag[1..] : tag;

        if (!Version.TryParse(versionText, out Version? version))
            throw new UpdateException(UpdateProblem.BadRelease, "The release tag is not a version: " + tag);

        string pageUrl = ReadString(root, "html_url");

        if (!pageUrl.StartsWith(PagePrefix, StringComparison.Ordinal))
            throw new UpdateException(UpdateProblem.BadRelease, "The release page is not on Bastion's repository.");

        string assetName = SetupName(versionText, architecture);

        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        foreach (JsonElement asset in assets.EnumerateArray())
        {
            if (!string.Equals(ReadString(asset, "name"), assetName, StringComparison.OrdinalIgnoreCase))
                continue;

            string downloadUrl = ReadString(asset, "browser_download_url");

            if (!downloadUrl.StartsWith(DownloadPrefix, StringComparison.Ordinal))
                throw new UpdateException(UpdateProblem.BadRelease, "The setup program's link is not on Bastion's repository.");

            string body = ReadString(root, "body");
            return new ReleaseInfo
            {
                Version = version,
                PublishedAt = ReadTime(root, "published_at"),
                PageUrl = pageUrl,
                Summary = ReadSummary(body),
                Highlights = ReadHighlights(body),
                AssetName = assetName,
                DownloadUrl = downloadUrl,
                Size = asset.TryGetProperty("size", out JsonElement size) && size.TryGetInt64(out long bytes) ? bytes : 0,
                Sha256 = ReadDigest(ReadString(asset, "digest"))
            };
        }

        return null;
    }

    private static string ReadString(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String)
            return value.GetString() ?? string.Empty;

        return string.Empty;
    }

    private static DateTimeOffset ReadTime(JsonElement element, string name)
    {
        if (DateTimeOffset.TryParse(ReadString(element, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time))
            return time;

        return default;
    }

    /// <summary>
    /// "sha256:" and 64 hexadecimal digits, in lower case; anything else counts as no
    /// fingerprint.
    /// </summary>
    private static string ReadDigest(string digest)
    {
        if (!digest.StartsWith(DigestPrefix, StringComparison.OrdinalIgnoreCase))
            return string.Empty;

        string hex = digest[DigestPrefix.Length..].ToLowerInvariant();

        if (hex.Length != Sha256Length || !hex.All(Uri.IsHexDigit))
            return string.Empty;

        return hex;
    }

    /// <summary>
    /// The first line of the notes that is neither a heading nor a point, without the
    /// "Bastion Tweaker 0.7.0: " the release notes' title starts with.
    /// </summary>
    private static string ReadSummary(string body)
    {
        foreach (string line in Lines(body))
        {
            string trimmed = line.Trim();

            if (trimmed.Length == 0)
                continue;

            if (trimmed.StartsWith('#') || IsPoint(line))
                return string.Empty;

            return WithoutProductName(Plain(trimmed));
        }

        return string.Empty;
    }

    private static string WithoutProductName(string title)
    {
        int colon = title.IndexOf(": ", StringComparison.Ordinal);

        if (!title.StartsWith(ProductName, StringComparison.Ordinal) || colon < 0 || colon + 2 >= title.Length)
            return title;

        string rest = title[(colon + 2)..];
        return char.ToUpperInvariant(rest[0]) + rest[1..];
    }

    /// <summary>
    /// The first points of the notes' lists, without their markdown; points indented under
    /// another are left out.
    /// </summary>
    private static List<string> ReadHighlights(string body)
    {
        List<string> highlights = [];

        foreach (string line in Lines(body))
        {
            if (!IsPoint(line))
                continue;

            string text = Plain(line[2..].Trim());

            if (text.Length > 0)
                highlights.Add(text);

            if (highlights.Count == HighlightCount)
                break;
        }

        return highlights;
    }

    private static string[] Lines(string body)
    {
        return body.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
    }

    private static bool IsPoint(string line)
    {
        return line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal);
    }

    /// <summary>
    /// Text without links' addresses, bold or code marks.
    /// </summary>
    private static string Plain(string text)
    {
        string withoutLinks = LinkPattern().Replace(text, "$1");
        StringBuilder plain = new StringBuilder(withoutLinks.Length);

        foreach (char character in withoutLinks)
        {
            if (character != '*' && character != '`')
                plain.Append(character);
        }

        return plain.ToString().Trim();
    }
    #endregion

    #region Partial Methods
    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LinkPattern();
    #endregion
}
