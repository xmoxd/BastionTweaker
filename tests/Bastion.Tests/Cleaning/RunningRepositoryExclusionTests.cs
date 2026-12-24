using System.Diagnostics;
using System.Text.Json;
using Bastion.Agent.Enums;
using Bastion.Agent.Hosting;
using Bastion.Core.Interfaces;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Processes;
using Bastion.Windows.Storage.Sources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// The repository that contains the running agent is excluded automatically: nothing in
/// it is scanned as build output, planned or deleted. Git finds the repository; without
/// git, or when Bastion runs elevated and does not run git, the nearest folder above the
/// agent holding a .git entry is used.
/// </summary>
public sealed class RunningRepositoryExclusionTests : IDisposable
{
    #region Constants
    private const string RepositoryFolder = $@"{CleaningFixture.SourceFolder}\Bastion";
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    public RunningRepositoryExclusionTests()
    {
        // A checkout of Bastion with its own build output, the agent running from bin.
        fixture.Folder.WriteText($@"{RepositoryFolder}\src\Agent\Agent.csproj", "<Project />");
        fixture.Folder.CreateFile($@"{RepositoryFolder}\src\Agent\obj\project.assets.json", 2_000);
        fixture.Folder.CreateFile($@"{RepositoryFolder}\src\Agent\bin\Debug\Bastion.Agent.exe", 5_000);
        RunGit(fixture.Folder.PathOf(RepositoryFolder), "init", "-q");
    }

    #region Properties
    private string RepositoryRoot
    {
        get
        {
            return fixture.Folder.PathOf(RepositoryFolder);
        }
    }

    private string AgentFolder
    {
        get
        {
            return fixture.Folder.PathOf($@"{RepositoryFolder}\src\Agent\bin\Debug");
        }
    }
    #endregion

    #region Public Methods
    [Fact]
    public async Task TheAgentsRepositoryIsLeftOutOfTheScanAndThePlanAsync()
    {
        fixture.AutomaticExclusions = new RunningRepositoryExclusion(fixture.GitRepository, AgentFolder);

        await AssertRepositoryExcludedAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutGitOrYourOwnRightsTheNearestGitFolderAboveTheAgentIsUsedAsync(bool gitInstalled)
    {
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessRunner());
        string? gitPath = gitInstalled ? GitExecutableLocator.Find(Environment.GetEnvironmentVariable("PATH")) : null;
        IProcessRunner gitRunner = gitInstalled ? new UserRightsProcessRunner(new FixedElevationService(true), runner, new RefusingProcessRunner()) : runner;
        GitCommandRepository git = new GitCommandRepository(gitRunner, gitPath);
        fixture.AutomaticExclusions = new RunningRepositoryExclusion(git, AgentFolder);

        IReadOnlyList<string> exclusions = await fixture.AutomaticExclusions.GetExclusionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([RepositoryRoot], exclusions, StringComparer.OrdinalIgnoreCase);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task AnAgentOutsideAnyRepositoryExcludesNothingAsync()
    {
        string installed = fixture.Folder.CreateFolder(@"Program Files\Bastion");
        fixture.AutomaticExclusions = new RunningRepositoryExclusion(fixture.GitRepository, installed);

        IReadOnlyList<string> exclusions = await fixture.AutomaticExclusions.GetExclusionsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(exclusions);
    }

    [Fact]
    public async Task AnEditedPlanCannotDeleteFromTheAgentsRepositoryAsync()
    {
        fixture.AutomaticExclusions = new RunningRepositoryExclusion(fixture.GitRepository, AgentFolder);
        using StringAgentConsole planConsole = new StringAgentConsole();
        Assert.Equal(AgentExitCode.Success, await fixture.RunAgentAsync(["clean", "storage", "--plan"], planConsole));
        string planId = JsonDocument.Parse(planConsole.OutputText).RootElement.GetProperty("id").GetString()!;
        string planPath = Path.Join(fixture.AppDataRoot, "plans", $"{planId}.json");

        // The plan file loses its exclusions and gains the agent's own obj folder.
        string objFolder = Path.Join(RepositoryRoot, @"src\Agent\obj");
        string projectFolder = Path.Join(RepositoryRoot, @"src\Agent");
        System.Text.Json.Nodes.JsonNode plan = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(planPath, TestContext.Current.CancellationToken))!;
        plan["exclusions"] = new System.Text.Json.Nodes.JsonArray();
        plan["items"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject
        {
            ["kind"] = "buildOutputFolder",
            ["category"] = "buildOutput",
            ["path"] = objFolder,
            ["allowedRoot"] = projectFolder,
            ["resolvedAllowedRoot"] = FinalPath.Resolve(projectFolder),
            ["isFolder"] = true,
            ["isLink"] = false,
            ["sizeOnDisk"] = 4096,
            ["fileCount"] = 1
        });
        await File.WriteAllTextAsync(planPath, plan.ToJsonString(), TestContext.Current.CancellationToken);

        using StringAgentConsole applyConsole = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply"], applyConsole);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(Path.Join(objFolder, "project.assets.json")));
        using JsonDocument run = JsonDocument.Parse(applyConsole.OutputText);
        Assert.Contains(run.RootElement.GetProperty("skipped").EnumerateArray(), skip => skip.GetProperty("reason").GetString() == "excluded" && string.Equals(skip.GetProperty("path").GetString(), objFolder, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TheRealAgentExcludesTheRepositoryItWasBuiltInAsync()
    {
        HostApplicationBuilder builder = AgentHostBuilder.Create([]);
        using IHost host = builder.Build();
        IAutomaticExclusionSource? source = host.Services.GetService<IAutomaticExclusionSource>();

        Assert.NotNull(source);
        IReadOnlyList<string> exclusions = await source.GetExclusionsAsync(TestContext.Current.CancellationToken);
        Assert.Contains(FindSolutionFolder(), exclusions, StringComparer.OrdinalIgnoreCase);
    }
    #endregion

    #region Private Methods
    private async Task AssertRepositoryExcludedAsync()
    {
        using StringAgentConsole scanConsole = new StringAgentConsole();
        Assert.Equal(AgentExitCode.Success, await fixture.RunAgentAsync(["scan", "storage"], scanConsole));
        using JsonDocument report = JsonDocument.Parse(scanConsole.OutputText);
        List<string> buildOutput = report.RootElement.GetProperty("findings").EnumerateArray()
            .Where(finding => finding.GetProperty("category").GetString() == "buildOutput")
            .Select(finding => finding.GetProperty("path").GetString()!)
            .ToList();
        Assert.DoesNotContain(buildOutput, path => StoragePath.IsSameOrInside(path, RepositoryRoot));
        Assert.Contains(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\bin"), buildOutput, StringComparer.OrdinalIgnoreCase);

        using StringAgentConsole planConsole = new StringAgentConsole();
        Assert.Equal(AgentExitCode.Success, await fixture.RunAgentAsync(["clean", "storage", "--plan"], planConsole));
        using JsonDocument plan = JsonDocument.Parse(planConsole.OutputText);
        Assert.DoesNotContain(plan.RootElement.GetProperty("items").EnumerateArray(), item => StoragePath.IsSameOrInside(item.GetProperty("path").GetString()!, RepositoryRoot));
        Assert.Contains(RepositoryRoot, plan.RootElement.GetProperty("exclusions").EnumerateArray().Select(path => path.GetString()!), StringComparer.OrdinalIgnoreCase);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion

    #region Static Methods
    private static string FindSolutionFolder()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory != null && !File.Exists(Path.Join(directory.FullName, "Bastion.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }

    private static void RunGit(string workingDirectory, params string[] arguments)
    {
        ProcessStartInfo startInfo = new ProcessStartInfo("git") { WorkingDirectory = workingDirectory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo)!;
        string error = process.StandardError.ReadToEnd();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} failed: {error}");
    }
    #endregion
}
