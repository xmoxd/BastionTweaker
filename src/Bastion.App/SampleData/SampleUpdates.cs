using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Windows.Updates;

namespace Bastion.App.SampleData;

/// <summary>
/// Updates on the fictional PC: GitHub is never asked. A check finds the next minor
/// version, the download only counts up for a few seconds, and nothing is installed.
/// With --sample-update-mismatch the download ends as a file that did not match.
/// </summary>
public sealed class SampleUpdates : IReleaseSource, IUpdateDownloader, ISetupLauncher
{
    #region Constants
    public const string MismatchArgument = "--sample-update-mismatch";
    private const long SampleSize = 78L * 1024 * 1024;
    private const int DownloadSteps = 40;
    private const string ExpectedFingerprint = "ec00f1c4d8a2b97e0c6f3a51d2e98b47a0c3f6e1d5b2a9c8e7f40312cbf0b";
    private const string ActualFingerprint = "4a1e9c07b3d8f2a6e5c1b0d94f7a3e2c8b6d5f1a0e9c7b3d2a4f6e8c177d2";
    #endregion

    #region Static Fields
    private static readonly TimeSpan checkTime = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan stepTime = TimeSpan.FromMilliseconds(150);
    #endregion

    #region Fields
    private readonly TimeProvider time;
    #endregion

    public SampleUpdates(TimeProvider time)
    {
        this.time = time;
    }

    #region Public Methods
    public async Task<ReleaseInfo?> GetLatestAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(checkTime, cancellationToken);
        Version current = UpdateCenter.Normalize(UpdateCenter.RunningVersion());
        string next = new Version(current.Major, current.Minor + 1, 0).ToString(3);
        return new ReleaseInfo
        {
            Version = Version.Parse(next),
            PublishedAt = time.GetUtcNow().AddDays(-2),
            PageUrl = SettingsViewModel.ReleasePageUrl,
            Summary = "Folders in the vault, backup codes and a tray icon.",
            Highlights = ["Folders in the vault, with right-click menus.", "Backup codes for your accounts.", "Bastion can keep running in the notification area."],
            AssetName = GitHubReleaseParser.SetupName(next, GitHubReleaseSource.Architecture()),
            DownloadUrl = GitHubReleaseParser.DownloadPrefix + "v" + next + "/" + GitHubReleaseParser.SetupName(next, GitHubReleaseSource.Architecture()),
            Size = SampleSize,
            Sha256 = ExpectedFingerprint
        };
    }

    public async Task<string> DownloadAsync(ReleaseInfo release, IProgress<long> progress, CancellationToken cancellationToken)
    {
        for (int step = 1; step <= DownloadSteps; step++)
        {
            await Task.Delay(stepTime, cancellationToken);
            progress.Report(release.Size * step / DownloadSteps);
        }

        if (Environment.GetCommandLineArgs().Contains(MismatchArgument, StringComparer.OrdinalIgnoreCase))
            throw new UpdateMismatchException(release.Sha256, ActualFingerprint, "Sample data: the file did not match.");

        return release.AssetName;
    }

    public void Start(string setupPath)
    {
        throw new UpdateException(UpdateProblem.SetupNotStarted, "sample data installs nothing.");
    }
    #endregion
}
