using System.Diagnostics;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Processes;
using Bastion.Windows.Security;
using Bastion.Windows.Storage.Sources;

namespace Bastion.Tests.Processes;

/// <summary>
/// The real launch Bastion uses for git when it runs elevated: git started with the
/// signed-in user's token taken from the Windows shell. Each check must answer within a
/// few seconds. The test needs an elevated run with a non-elevated desktop shell, so it is
/// skipped otherwise: unelevated, without a shell, or where the shell itself runs elevated,
/// as on CI runners.
/// </summary>
[Collection(TimingGroup.Name)]
public sealed class GitLaunchWorkflowTests : IDisposable
{
    #region Constants
    private const int CheckCount = 5;
    #endregion

    #region Static Fields
    private static readonly TimeSpan longestCheck = TimeSpan.FromSeconds(3);

    // Bastion's refusals that come from the session, not from the launch.
    private static readonly string[] sessionReasons = ["There is no Windows shell", "The Windows shell itself runs elevated", "The Windows shell runs as another account"];
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    #endregion

    #region Public Methods
    [Fact]
    public async Task GitStartedWithYourOwnRightsAnswersEachCheckWithinSecondsAsync()
    {
        if (!new ElevationService().IsProcessElevated())
            Assert.Skip("Needs an elevated run: the user's own token is used only when Bastion is elevated.");

        string? gitPath = GitExecutableLocator.Find(Environment.GetEnvironmentVariable("PATH"));

        if (gitPath == null)
            Assert.Skip("Git is not on PATH.");

        ProcessRunner userRights = ProcessRunner.WithUserToken();

        try
        {
            await userRights.RunAsync(gitPath, ["--version"], new Dictionary<string, string>(), Environment.SystemDirectory, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        catch (UserRightsUnavailableException exception) when (sessionReasons.Any(reason => exception.Message.StartsWith(reason, StringComparison.Ordinal)))
        {
            Assert.Skip($"This session has no non-elevated shell rights: {exception.Message}");
        }

        string repository = folder.CreateFolder("repo");
        folder.CreateFile(@"repo\App\bin\App.dll", 1_000);
        folder.CreateFile(@"repo\App\obj\project.assets.json", 1_000);
        GitCommandLine.Run(repository, "init", "-q");
        GitCommandLine.Run(repository, "add", "-f", "App/bin/App.dll");
        GitCommandRepository git = new GitCommandRepository(userRights, gitPath);
        List<string> folders = [Path.Join(repository, @"App\bin"), Path.Join(repository, @"App\obj")];

        for (int check = 0; check < CheckCount; check++)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            IReadOnlyList<GitTrackingResult> results = await git.GetTrackingAsync(folders, TestContext.Current.CancellationToken);
            stopwatch.Stop();

            Assert.True(stopwatch.Elapsed < longestCheck, $"Check {check + 1} took {stopwatch.Elapsed.TotalSeconds:0.0} s.");
            Assert.True(results[0].State != GitTracking.Failed, results[0].Detail);
            Assert.Equal([GitTracking.Tracked, GitTracking.Untracked], results.Select(result => result.State));
        }
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
