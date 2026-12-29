using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// GitHub, the download and the setup program for update tests: the release to answer
/// with, a problem to throw, and what was downloaded and started.
/// </summary>
public sealed class FakeUpdates : IReleaseSource, IUpdateDownloader, ISetupLauncher
{
    #region Properties
    public ReleaseInfo? Release { get; set; }

    public UpdateException? CheckProblem { get; set; }

    public UpdateException? DownloadProblem { get; set; }

    public bool StartFails { get; set; }

    public int Checks { get; private set; }

    public List<string> Downloaded { get; } = [];

    public List<string> Started { get; } = [];
    #endregion

    #region Public Methods
    public Task<ReleaseInfo?> GetLatestAsync(CancellationToken cancellationToken)
    {
        Checks++;

        if (CheckProblem != null)
            throw CheckProblem;

        return Task.FromResult(Release);
    }

    public Task<string> DownloadAsync(ReleaseInfo release, IProgress<long> progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (DownloadProblem != null)
            throw DownloadProblem;

        progress.Report(release.Size / 2);
        progress.Report(release.Size);
        Downloaded.Add(release.AssetName);
        return Task.FromResult(@"C:\ProgramData\Bastion Tweaker\updates\" + release.AssetName);
    }

    public void Start(string setupPath)
    {
        if (StartFails)
            throw new UpdateException(UpdateProblem.SetupNotStarted, "The file was not found.");

        Started.Add(setupPath);
    }
    #endregion

    #region Static Methods
    public static ReleaseInfo Version(string version)
    {
        string name = "BastionTweaker-" + version + "-setup-x64.exe";
        return new ReleaseInfo { Version = System.Version.Parse(version), PageUrl = "https://github.com/xmoxd/BastionTweaker/releases/tag/v" + version, Summary = "Folders in the vault, backup codes and a tray icon.", Highlights = ["Folders in the vault.", "Backup codes."], AssetName = name, DownloadUrl = "https://github.com/xmoxd/BastionTweaker/releases/download/v" + version + "/" + name, Size = 78L * 1024 * 1024, Sha256 = new string('e', 64) };
    }
    #endregion
}
