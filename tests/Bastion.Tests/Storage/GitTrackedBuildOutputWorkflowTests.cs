using System.Text.Json;
using Bastion.Agent.Enums;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Processes;
using Bastion.Windows.Storage.Sources;

namespace Bastion.Tests.Storage;

/// <summary>
/// A bin or obj folder that git tracks any file in is "review", not safe. Bastion asks
/// git and never reads the index itself. Without git, or outside a repository, the
/// evidence rule alone decides; when git cannot answer the folder is "review". Bastion runs
/// elevated, so git is started with the signed-in user's own rights, and when those rights
/// cannot be had the folder is "review" too. Git runs once for each repository, not for
/// each folder, and not at all outside a repository; a call that takes too long is stopped
/// and its folders are "review" with their own reason. Git runs from PATH by full path,
/// never with a scanned folder as its working folder, and with the repository's fsmonitor
/// and hooks switched off, so a repository's own configuration cannot start a program.
/// </summary>
public sealed class GitTrackedBuildOutputWorkflowTests : IDisposable
{
    #region Constants
    private const string VerifiedKey = "Storage_Build_Output";
    private const string TrackedKey = "Storage_Build_OutputTracked";
    private const string UncheckedKey = "Storage_Build_OutputUnchecked";
    private const string TimedOutKey = "Storage_Build_OutputGitTimedOut";
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    #region Properties
    private string SourceRoot
    {
        get
        {
            return fixture.Folder.PathOf(CleaningFixture.SourceFolder);
        }
    }
    #endregion

    #region Public Methods
    [Fact]
    public async Task BuildOutputWithATrackedFileIsMarkedForReviewAndLeftOutOfThePlanAsync()
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        GitCommandLine.Run(SourceRoot, "add", "-f", "App/bin/Debug/App.dll", "App/App.csproj");

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        JsonElement appBin = findings[SourcePath(@"App\bin")];
        Assert.Equal("review", appBin.GetProperty("safety").GetString());
        Assert.Equal(TrackedKey, appBin.GetProperty("explanationKey").GetString());
        Assert.Equal(SourcePath(@"App\bin\Debug\App.dll"), appBin.GetProperty("facts").GetProperty("trackedFile").GetString(), ignoreCase: true);
        AssertSafe(findings, @"App\obj");
        AssertSafe(findings, @"Lib\obj");

        List<string> planned = await PlanBuildOutputAsync();
        Assert.Equal([SourcePath(@"App\obj"), SourcePath(@"Lib\obj")], planned);
    }

    [Fact]
    public async Task ManyTrackedFilesStillGiveOneTrackedFileAsync()
    {
        for (int index = 0; index < 50; index++)
        {
            fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\App\bin\Debug\extra{index}.dll", 100);
        }

        GitCommandLine.Run(SourceRoot, "init", "-q");
        GitCommandLine.Run(SourceRoot, "add", "-f", "App/bin");

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        string trackedFile = findings[SourcePath(@"App\bin")].GetProperty("facts").GetProperty("trackedFile").GetString()!;
        Assert.StartsWith(SourcePath(@"App\bin") + Path.DirectorySeparatorChar, trackedFile, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(trackedFile));
    }

    [Fact]
    public async Task UntrackedBuildOutputInARepositoryStaysSafeAsync()
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        GitCommandLine.Run(SourceRoot, "add", "App/App.csproj", "Lib/Lib.csproj");

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        AssertSafe(findings, @"App\bin");
        AssertSafe(findings, @"App\obj");
        AssertSafe(findings, @"Lib\obj");
    }

    [Fact]
    public async Task WithoutGitTheEvidenceRuleAloneDecidesAsync()
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        GitCommandLine.Run(SourceRoot, "add", "-f", "App/bin/Debug/App.dll");
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessRunner());
        fixture.GitRepository = new GitCommandRepository(runner, null);

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        AssertSafe(findings, @"App\bin");
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task WhenElevatedGitRunsWithYourOwnRightsAndBuildOutputStaysSafeAsync()
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        RecordingProcessRunner elevatedRunner = new RecordingProcessRunner(new ProcessResult { ExitCode = 1, ErrorOutput = "error: started with administrator rights" });
        RecordingProcessRunner ownRightsRunner = new RecordingProcessRunner(new ProcessRunner());
        fixture.GitRepository = CleaningFixture.CreateGitRepository(new UserRightsProcessRunner(new FixedElevationService(true), elevatedRunner, ownRightsRunner));

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        Assert.Empty(elevatedRunner.Calls);
        Assert.Single(ownRightsRunner.Calls);
        Assert.All(findings.Values, finding =>
        {
            Assert.Equal("safe", finding.GetProperty("safety").GetString());
            Assert.Equal(VerifiedKey, finding.GetProperty("explanationKey").GetString());
        });
        Assert.NotEmpty(await PlanBuildOutputAsync());
    }

    [Fact]
    public async Task WhenYourOwnRightsCannotBeHadBuildOutputIsMarkedForReviewAsync()
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        RecordingProcessRunner elevatedRunner = new RecordingProcessRunner(new ProcessRunner());
        fixture.GitRepository = CleaningFixture.CreateGitRepository(new UserRightsProcessRunner(new FixedElevationService(true), elevatedRunner, new RefusingProcessRunner()));

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        Assert.Empty(elevatedRunner.Calls);
        Assert.All(findings.Values, finding =>
        {
            Assert.Equal("review", finding.GetProperty("safety").GetString());
            Assert.Equal(UncheckedKey, finding.GetProperty("explanationKey").GetString());
        });
        Assert.Empty(await PlanBuildOutputAsync());
    }

    [Theory]
    [InlineData(128, "fatal: not a git repository (or any of the parent directories): .git", "safe", VerifiedKey)]
    [InlineData(128, "fatal: detected dubious ownership in repository at 'C:/somewhere'", "review", UncheckedKey)]
    [InlineData(1, "error: something else went wrong", "review", UncheckedKey)]
    public async Task GitsAnswerDecidesBetweenTheEvidenceRuleAndReviewAsync(int exitCode, string errorOutput, string expectedSafety, string expectedKey)
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessResult { ExitCode = exitCode, ErrorOutput = errorOutput });
        fixture.GitRepository = CleaningFixture.CreateGitRepository(runner);

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        Assert.Single(runner.Calls);
        Assert.All(findings.Values, finding =>
        {
            Assert.Equal(expectedSafety, finding.GetProperty("safety").GetString());
            Assert.Equal(expectedKey, finding.GetProperty("explanationKey").GetString());
        });
    }

    [Fact]
    public async Task EachRepositoryIsAskedOnceAndFoldersOutsideEveryRepositoryNeverRunGitAsync()
    {
        GitCommandLine.Run(SourcePath("App"), "init", "-q");
        GitCommandLine.Run(SourcePath("App"), "add", "-f", "bin/Debug/App.dll");
        GitCommandLine.Run(SourcePath("Lib"), "init", "-q");
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessRunner());
        fixture.GitRepository = CleaningFixture.CreateGitRepository(runner);

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        Assert.Equal([SourcePath("App"), SourcePath("Lib")], runner.Calls.Select(call => call.Arguments[5]).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(TrackedKey, findings[SourcePath(@"App\bin")].GetProperty("explanationKey").GetString());
        AssertSafe(findings, @"App\obj");
        AssertSafe(findings, @"Lib\obj");
    }

    [Fact]
    public async Task OutsideEveryRepositoryGitIsNotRunAsync()
    {
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessRunner());
        fixture.GitRepository = CleaningFixture.CreateGitRepository(runner);

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        Assert.Empty(runner.Calls);
        AssertSafe(findings, @"App\bin");
        AssertSafe(findings, @"App\obj");
        AssertSafe(findings, @"Lib\obj");
    }

    [Fact]
    public async Task WhenGitTakesTooLongTheFoldersAreMarkedForReviewWithTheirOwnReasonAsync()
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        RecordingProcessRunner runner = new RecordingProcessRunner(new TimingOutProcessRunner());
        fixture.GitRepository = CleaningFixture.CreateGitRepository(runner);

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        Assert.Single(runner.Calls);
        Assert.Equal(3, findings.Count);
        Assert.All(findings.Values, finding =>
        {
            Assert.Equal("review", finding.GetProperty("safety").GetString());
            Assert.Equal(TimedOutKey, finding.GetProperty("explanationKey").GetString());
            Assert.Equal("'git.exe' did not finish within 10 seconds.", finding.GetProperty("facts").GetProperty("gitDetail").GetString());
        });
        Assert.Empty(await PlanBuildOutputAsync());
    }

    [Fact]
    public async Task ATrackedFileInAFolderWithANameOutsideAsciiIsFoundAsync()
    {
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\Café ☕\Café.csproj", "<Project />");
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Café ☕\obj\project.assets.json", 1_000);
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Café ☕\Bin\Données.dll", 1_000);
        GitCommandLine.Run(SourceRoot, "init", "-q");
        GitCommandLine.Run(SourceRoot, "add", "-f", "Café ☕/Bin/Données.dll");

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        JsonElement bin = findings[SourcePath(@"Café ☕\Bin")];
        Assert.Equal(TrackedKey, bin.GetProperty("explanationKey").GetString());
        Assert.Equal(SourcePath(@"Café ☕\Bin\Données.dll"), bin.GetProperty("facts").GetProperty("trackedFile").GetString(), ignoreCase: true);
        AssertSafe(findings, @"Café ☕\obj");
    }

    [Fact]
    public async Task GitRunsByFullPathOutsideTheScannedFoldersWithItsProgramsSwitchedOffAsync()
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessRunner());
        fixture.GitRepository = CleaningFixture.CreateGitRepository(runner);

        await ScanBuildOutputAsync();

        ProcessCall call = Assert.Single(runner.Calls);
        Assert.True(Path.IsPathFullyQualified(call.FileName), call.FileName);
        Assert.Equal("git.exe", Path.GetFileName(call.FileName), ignoreCase: true);
        Assert.Equal(["-c", "core.fsmonitor=false", "-c", "core.hooksPath="], call.Arguments.Take(4));
        Assert.Equal("-C", call.Arguments[4]);
        Assert.NotNull(call.WorkingDirectory);
        Assert.True(Path.IsPathFullyQualified(call.WorkingDirectory!));
        Assert.False(call.WorkingDirectory!.StartsWith(fixture.Folder.Root, StringComparison.OrdinalIgnoreCase), call.WorkingDirectory);
        Assert.Equal("C", call.Environment["LC_ALL"]);
        Assert.Equal("C", call.Environment["LANGUAGE"]);
        Assert.Equal("0", call.Environment["GIT_TERMINAL_PROMPT"]);
        Assert.Equal("0", call.Environment["GIT_OPTIONAL_LOCKS"]);

        // One listing from the top of the repository, limited to files under bin and obj folders.
        Assert.Equal(SourceRoot, call.Arguments[5], ignoreCase: true);
        Assert.Equal(["ls-files", "-z", "--cached", "--", ":(glob,icase)**/bin/**", ":(glob,icase)**/obj/**"], call.Arguments.Skip(6));
    }

    [Fact]
    public async Task ARepositorysFileSystemMonitorIsNeverStartedAsync()
    {
        GitCommandLine.Run(SourceRoot, "init", "-q");
        GitCommandLine.Run(SourceRoot, "add", "-f", "App/bin/Debug/App.dll");
        string marker = fixture.Folder.PathOf("fsmonitor-ran.txt");
        string script = fixture.Folder.WriteText("fsmonitor.sh", $"#!/bin/sh\necho ran > \"{marker.Replace('\\', '/')}\"\nexit 1\n");
        GitCommandLine.Run(SourceRoot, "config", "core.fsmonitor", script.Replace('\\', '/'));

        // The trap works: git started without the overrides runs the monitor.
        GitCommandLine.Run(SourcePath(@"App\bin"), "ls-files");
        Assert.True(File.Exists(marker));
        File.Delete(marker);

        Dictionary<string, JsonElement> findings = await ScanBuildOutputAsync();

        Assert.False(File.Exists(marker));
        Assert.Equal(TrackedKey, findings[SourcePath(@"App\bin")].GetProperty("explanationKey").GetString());
    }
    #endregion

    #region Private Methods
    private string SourcePath(string relativePath)
    {
        return Path.Join(SourceRoot, relativePath);
    }

    private async Task<Dictionary<string, JsonElement>> ScanBuildOutputAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["scan", "storage"], console);
        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);

        return document.RootElement.GetProperty("findings").EnumerateArray()
            .Where(finding => finding.GetProperty("category").GetString() == "buildOutput")
            .ToDictionary(finding => finding.GetProperty("path").GetString()!, finding => finding.Clone(), StringComparer.OrdinalIgnoreCase);
    }

    private async Task<List<string>> PlanBuildOutputAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--plan"], console);
        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);

        return document.RootElement.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("kind").GetString() == "buildOutputFolder")
            .Select(item => item.GetProperty("path").GetString()!)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void AssertSafe(Dictionary<string, JsonElement> findings, string relativePath)
    {
        JsonElement finding = findings[SourcePath(relativePath)];
        Assert.Equal("safe", finding.GetProperty("safety").GetString());
        Assert.Equal(VerifiedKey, finding.GetProperty("explanationKey").GetString());
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion
}
