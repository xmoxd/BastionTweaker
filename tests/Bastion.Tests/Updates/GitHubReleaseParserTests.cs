using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Models;
using Bastion.Windows.Updates;

namespace Bastion.Tests.Updates;

/// <summary>
/// GitHub's answer for the latest release: the version, the notes, the setup program for
/// this processor with its fingerprint, and the links that are refused.
/// </summary>
public sealed class GitHubReleaseParserTests
{
    #region Constants
    private const string Fingerprint = "ec00f1c4d8a2b97e0c6f3a51d2e98b47a0c3f6e1d5b2a9c8e7f40312acbf0b11";
    private const string Notes = "Folders in the vault, backup codes and a tray icon.\n\n## What's new\n\n- **Folders** in the vault, with [right-click menus](https://github.com/xmoxd/BastionTweaker/issues/1).\n  - an indented point\n- Backup codes for `two-factor` sign-in.\n* Bastion can keep running in the notification area.";
    #endregion

    #region Public Methods
    [Fact]
    public void TheReleaseIsReadWithItsSetupProgramAndFingerprint()
    {
        ReleaseInfo? release = GitHubReleaseParser.Parse(Answer(), "x64");

        Assert.NotNull(release);
        Assert.Equal(new Version(0, 7, 0), release.Version);
        Assert.Equal(new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.Zero), release.PublishedAt);
        Assert.Equal("BastionTweaker-0.7.0-setup-x64.exe", release.AssetName);
        Assert.Equal("https://github.com/xmoxd/BastionTweaker/releases/download/v0.7.0/BastionTweaker-0.7.0-setup-x64.exe", release.DownloadUrl);
        Assert.Equal(81_788_928, release.Size);
        Assert.Equal(Fingerprint, release.Sha256);
        Assert.Equal("Folders in the vault, backup codes and a tray icon.", release.Summary);
        Assert.Equal(["Folders in the vault, with right-click menus.", "Backup codes for two-factor sign-in.", "Bastion can keep running in the notification area."], release.Highlights);
    }

    [Fact]
    public void TheNotesTitleLosesTheProductNameForTheCard()
    {
        string answer = Answer().Replace("Folders in the vault, backup codes and a tray icon.", "Bastion Tweaker 0.7.0: folders and backup codes in the vault.", StringComparison.Ordinal);

        ReleaseInfo? release = GitHubReleaseParser.Parse(answer, "x64");

        Assert.NotNull(release);
        Assert.Equal("Folders and backup codes in the vault.", release.Summary);
    }

    [Fact]
    public void AnotherProcessorsSetupProgramIsNotOffered()
    {
        Assert.Null(GitHubReleaseParser.Parse(Answer(), "arm64"));
    }

    [Fact]
    public void DraftsAndPreReleasesAreNotOffered()
    {
        Assert.Null(GitHubReleaseParser.Parse(Answer(prerelease: true), "x64"));
    }

    [Fact]
    public void AFingerprintThatIsNotSha256CountsAsNone()
    {
        ReleaseInfo? release = GitHubReleaseParser.Parse(Answer(digest: "md5:0123"), "x64");

        Assert.NotNull(release);
        Assert.Empty(release.Sha256);
    }

    [Fact]
    public void ADownloadLinkOutsideBastionsRepositoryIsRefused()
    {
        UpdateException problem = Assert.Throws<UpdateException>(() => GitHubReleaseParser.Parse(Answer(download: "https://contoso.example/BastionTweaker-0.7.0-setup-x64.exe"), "x64"));

        Assert.Equal(UpdateProblem.BadRelease, problem.Problem);
    }

    [Fact]
    public void ATagThatIsNotAVersionOrAnswerThatIsNotJsonIsRefused()
    {
        Assert.Throws<UpdateException>(() => GitHubReleaseParser.Parse(Answer(tag: "latest"), "x64"));
        Assert.Throws<UpdateException>(() => GitHubReleaseParser.Parse("<html>", "x64"));
    }
    #endregion

    #region Static Methods
    private static string Answer(bool prerelease = false, string digest = "sha256:" + Fingerprint, string download = "https://github.com/xmoxd/BastionTweaker/releases/download/v0.7.0/BastionTweaker-0.7.0-setup-x64.exe", string tag = "v0.7.0")
    {
        string notes = System.Text.Json.JsonSerializer.Serialize(Notes);
        return "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":" + (prerelease ? "true" : "false") + ",\"html_url\":\"https://github.com/xmoxd/BastionTweaker/releases/tag/" + tag + "\",\"published_at\":\"2027-01-02T10:00:00Z\",\"body\":" + notes + ",\"assets\":[{\"name\":\"BastionTweaker-0.7.0-setup-x64.exe\",\"size\":81788928,\"digest\":\"" + digest + "\",\"browser_download_url\":\"" + download + "\"},{\"name\":\"checksums.txt\",\"size\":10,\"browser_download_url\":\"https://github.com/xmoxd/BastionTweaker/releases/download/v0.7.0/checksums.txt\"}]}";
    }
    #endregion
}
