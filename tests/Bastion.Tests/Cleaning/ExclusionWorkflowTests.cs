using System.Text.Json;
using Bastion.Agent.Enums;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Cleaning;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// Exclusions: "--exclude &lt;path&gt;" on "scan storage" and "clean storage", repeatable,
/// and a list kept in Bastion's data folder, managed with "exclude add", "exclude remove"
/// and "exclude list". An excluded path never appears in a scan or a plan, and the
/// deleter checks exclusions itself, so a path excluded after planning is still kept.
/// </summary>
public sealed class ExclusionWorkflowTests : IDisposable
{
    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    #region Public Methods
    [Theory]
    [InlineData(@"App\bin")]
    [InlineData(@"APP\BIN\")]
    public async Task AnExcludedFolderIsLeftOutOfTheScanAsync(string excluded)
    {
        // A project whose name starts like the excluded folder's must stay.
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\App2\App2.csproj", "<Project />");
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\App2\obj\project.assets.json", 1_000);
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\App2\bin2\keep.dll", 1_000);

        List<string> paths = await ScanBuildOutputAsync(["scan", "storage", "--exclude", SourcePath(excluded)]);

        string[] expected = [SourcePath(@"App\obj"), SourcePath(@"App2\obj"), SourcePath(@"Lib\obj")];
        Assert.Equal(expected.Order(StringComparer.OrdinalIgnoreCase), paths);
    }

    [Fact]
    public async Task ExcludeCanBeRepeatedAsync()
    {
        List<string> paths = await ScanBuildOutputAsync(["scan", "storage", "--exclude", SourcePath(@"App\bin"), "--exclude", SourcePath("Lib")]);

        Assert.Equal([SourcePath(@"App\obj")], paths);
    }

    [Fact]
    public async Task ThePlanHoldsNothingThatOverlapsAnExcludedPathAsync()
    {
        // work2 sits beside work: excluding work must not exclude it.
        fixture.Folder.CreateFile($@"{CleaningFixture.TempFolder}\work2\old.dat", 1_000);
        fixture.MakeOld($@"{CleaningFixture.TempFolder}\work2\old.dat");
        string nested = TempPath(@"work\nested");

        JsonElement plan = await PlanAsync(["clean", "storage", "--plan", "--exclude", nested, "--exclude", SourcePath("Lib")]);

        List<string> paths = plan.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("path").GetString()!).ToList();
        Assert.DoesNotContain(TempPath("work"), paths, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(SourcePath(@"Lib\obj"), paths, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(TempPath("work2"), paths, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(TempPath("download.tmp"), paths, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(SourcePath(@"App\obj"), paths, StringComparer.OrdinalIgnoreCase);
        List<string> exclusions = plan.GetProperty("exclusions").EnumerateArray().Select(path => path.GetString()!).ToList();
        Assert.Contains(nested, exclusions, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(SourcePath("Lib"), exclusions, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheKeptListIsManagedWithTheExcludeCommandsAndUsedByEveryPlanAsync()
    {
        string download = TempPath("download.tmp");

        (AgentExitCode added, JsonElement afterAdd) = await RunForJsonAsync(["exclude", "add", download.ToUpperInvariant() + @"\"]);
        Assert.Equal(AgentExitCode.Success, added);
        Assert.Equal([download], afterAdd.EnumerateArray().Select(path => path.GetString()!), StringComparer.OrdinalIgnoreCase);

        (AgentExitCode listed, JsonElement list) = await RunForJsonAsync(["exclude", "list"]);
        Assert.Equal(AgentExitCode.Success, listed);
        Assert.Equal([download], list.EnumerateArray().Select(path => path.GetString()!), StringComparer.OrdinalIgnoreCase);
        Assert.True(File.Exists(Path.Join(fixture.AppDataRoot, "settings", "exclusions.json")));

        JsonElement plan = await PlanAsync(["clean", "storage", "--plan"]);
        Assert.DoesNotContain(plan.GetProperty("items").EnumerateArray(), item => string.Equals(item.GetProperty("path").GetString(), download, StringComparison.OrdinalIgnoreCase));

        (AgentExitCode removed, JsonElement afterRemove) = await RunForJsonAsync(["exclude", "remove", download]);
        Assert.Equal(AgentExitCode.Success, removed);
        Assert.Equal(0, afterRemove.GetArrayLength());

        plan = await PlanAsync(["clean", "storage", "--plan"]);
        Assert.Contains(plan.GetProperty("items").EnumerateArray(), item => string.Equals(item.GetProperty("path").GetString(), download, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RemovingAPathThatIsNotExcludedFailsAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["exclude", "remove", TempPath("never-added")], console);

        Assert.Equal(AgentExitCode.CommandFailed, exitCode);
        Assert.NotEmpty(console.ErrorText);
    }

    [Theory]
    [InlineData("exclude")]
    [InlineData("exclude add")]
    [InlineData("exclude remove")]
    [InlineData("exclude add one two")]
    [InlineData("exclude list extra")]
    [InlineData("exclude purge")]
    [InlineData("scan storage --exclude")]
    [InlineData("clean storage --plan --exclude")]
    public async Task AMalformedExclusionCommandIsAUsageErrorAsync(string commandLine)
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(commandLine.Split(' '), console);

        Assert.Equal(AgentExitCode.UsageError, exitCode);
        Assert.Empty(console.OutputText);
    }

    [Fact]
    public async Task APathExcludedAfterPlanningIsKeptWhenThePlanIsAppliedAsync()
    {
        await PlanAsync(["clean", "storage", "--plan"]);
        using (StringAgentConsole console = new StringAgentConsole())
        {
            Assert.Equal(AgentExitCode.Success, await fixture.RunAgentAsync(["exclude", "add", TempPath("work")], console));
        }

        (AgentExitCode exitCode, JsonElement run) = await RunForJsonAsync(["clean", "storage", "--apply", "--exclude", SourcePath(@"App\bin")]);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(TempPath(@"work\old.log")));
        Assert.True(File.Exists(SourcePath(@"App\bin\Debug\App.dll")));
        Assert.False(File.Exists(TempPath("download.tmp")));
        List<string> excluded = run.GetProperty("skipped").EnumerateArray()
            .Where(skip => skip.GetProperty("reason").GetString() == "excluded")
            .Select(skip => skip.GetProperty("path").GetString()!)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        string[] expected = [SourcePath(@"App\bin"), TempPath("work")];
        Assert.Equal(expected.Order(StringComparer.OrdinalIgnoreCase), excluded);
    }

    [Fact]
    public void TheDeleterKeepsExcludedEntriesInsideWhatItDeletes()
    {
        string root = FinalPath.Resolve(fixture.Folder.Root);
        HandleDeleter deleter = new HandleDeleter([], new ExclusionList([TempPath(@"work\nested")]));
        List<CleanSkip> skipped = [];

        CleanDeletion deletion = deleter.Delete(new DeleteTarget { Path = TempPath("work"), ResolvedRoot = root }, CleanItemKind.TemporaryEntry, skipped);

        Assert.True(File.Exists(TempPath(@"work\nested\old.bin")));
        Assert.False(File.Exists(TempPath(@"work\old.log")));
        Assert.False(deletion.Removed);
        CleanSkip skip = Assert.Single(skipped);
        Assert.Equal(CleanSkipReason.Excluded, skip.Reason);
        Assert.Equal(TempPath(@"work\nested"), skip.Path, ignoreCase: true);
    }

    [Fact]
    public void TheDeleterMatchesAnExclusionNamedThroughAJunctionByWhereItLeads()
    {
        string alias = fixture.Folder.CreateJunction("alias", TempPath(@"work\nested"));
        HandleDeleter deleter = new HandleDeleter([], new ExclusionList([alias]));
        List<CleanSkip> skipped = [];

        deleter.Delete(new DeleteTarget { Path = TempPath("work"), ResolvedRoot = FinalPath.Resolve(fixture.Folder.Root) }, CleanItemKind.TemporaryEntry, skipped);

        Assert.True(File.Exists(TempPath(@"work\nested\old.bin")));
        Assert.Contains(skipped, skip => skip.Reason == CleanSkipReason.Excluded);
    }
    #endregion

    #region Private Methods
    private string SourcePath(string relativePath)
    {
        return fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\{relativePath}");
    }

    private string TempPath(string relativePath)
    {
        return fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\{relativePath}");
    }

    private async Task<List<string>> ScanBuildOutputAsync(string[] arguments)
    {
        (AgentExitCode exitCode, JsonElement report) = await RunForJsonAsync(arguments);
        Assert.Equal(AgentExitCode.Success, exitCode);

        return report.GetProperty("findings").EnumerateArray()
            .Where(finding => finding.GetProperty("category").GetString() == "buildOutput")
            .Select(finding => finding.GetProperty("path").GetString()!)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<JsonElement> PlanAsync(string[] arguments)
    {
        (AgentExitCode exitCode, JsonElement plan) = await RunForJsonAsync(arguments);
        Assert.Equal(AgentExitCode.Success, exitCode);
        return plan;
    }

    private async Task<(AgentExitCode ExitCode, JsonElement Output)> RunForJsonAsync(string[] arguments)
    {
        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(arguments, console);

        if (string.IsNullOrWhiteSpace(console.OutputText))
            return (exitCode, default);

        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        return (exitCode, document.RootElement.Clone());
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion
}
