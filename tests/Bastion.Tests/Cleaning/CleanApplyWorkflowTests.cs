using System.Text.Json;
using System.Text.Json.Nodes;
using Bastion.Agent.Enums;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Cleaning;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// "clean storage --apply": executes the latest plan, or the one named, under rules
/// checked again at deletion time: each item is opened by handle and its final path must
/// still be inside its allowed root; links are removed, never followed; build output goes
/// only while a project file sits beside it; files in use are skipped and recorded;
/// temporary files newer than 24 hours stay; a plan older than ten minutes is refused.
/// </summary>
public sealed class CleanApplyWorkflowTests : IDisposable
{
    #region Static Fields
    private static readonly string[] plannedFolders =
    [
        $@"{CleaningFixture.SourceFolder}\App\bin",
        $@"{CleaningFixture.SourceFolder}\App\obj",
        $@"{CleaningFixture.SourceFolder}\Lib\obj",
        $@"{CleaningFixture.HttpCacheFolder}\feed",
        $@"{CleaningFixture.TempFolder}\work"
    ];
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    #region Public Methods
    [Fact]
    public async Task ApplyingDeletesExactlyThePlannedFilesAndNothingElseAsync()
    {
        HashSet<string> before = fixture.ListFiles();
        string planId = await PlanAsync();

        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        HashSet<string> expected = before.Except(CleaningFixture.PlannedFiles.Select(fixture.Folder.PathOf), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(expected, fixture.ListFiles());
        Assert.All(plannedFolders, folder => Assert.False(Directory.Exists(fixture.Folder.PathOf(folder)), folder));
        Assert.True(Directory.Exists(fixture.Folder.PathOf(CleaningFixture.TempFolder)));
        Assert.True(Directory.Exists(fixture.Folder.PathOf(CleaningFixture.BobTempFolder)));
        Assert.True(Directory.Exists(fixture.Folder.PathOf(CleaningFixture.WindowsTempFolder)));
        Assert.True(Directory.Exists(fixture.Folder.PathOf(CleaningFixture.HttpCacheFolder)));
        Assert.True(File.Exists(Path.Join(fixture.Machine.JunctionTarget, "big.bin")));

        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        JsonElement run = document.RootElement;
        Assert.Equal("apply", run.GetProperty("mode").GetString());
        Assert.Equal("completed", run.GetProperty("outcome").GetString());
        Assert.Equal(planId, run.GetProperty("planId").GetString());
        Assert.Empty(run.GetProperty("skipped").EnumerateArray());
        Assert.Equal(CleaningFixture.PlannedFiles.Length, run.GetProperty("deleted").EnumerateArray().Sum(item => item.GetProperty("fileCount").GetInt64()));
        Assert.Equal(0, fixture.Machine.ComponentStoreCleaner.RunCount);
        Assert.True(run.GetProperty("bytesFreed").GetInt64() > 0);
        Assert.Equal(run.GetProperty("deleted").EnumerateArray().Sum(item => item.GetProperty("bytesFreed").GetInt64()), run.GetProperty("bytesFreed").GetInt64());
    }

    [Fact]
    public async Task APlanCanBeNamedByItsIdAsync()
    {
        string firstPlanId = await PlanAsync();
        await PlanAsync();

        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply", firstPlanId], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        Assert.Equal(firstPlanId, document.RootElement.GetProperty("planId").GetString());
    }

    [Fact]
    public async Task AnItemThatNowResolvesOutsideItsAllowedRootIsSkippedAsync()
    {
        await PlanAsync();

        // After planning, the project folder is swapped for a junction to a look-alike
        // folder elsewhere. The plan's path now leads outside the root it was made for.
        string lookAlike = fixture.Folder.CreateFolder("lookalike");
        fixture.Folder.WriteText(@"lookalike\Lib.csproj", "<Project />");
        string keptFile = fixture.Folder.CreateFile(@"lookalike\obj\keep.dat", 1_000);
        Directory.Move(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Lib"), fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Lib-moved"));
        fixture.Folder.CreateJunction($@"{CleaningFixture.SourceFolder}\Lib", lookAlike);

        (AgentExitCode exitCode, JsonElement run) = await ApplyAsync();

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(keptFile));
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Lib-moved\obj\project.assets.json")));
        AssertSkipped(run, $@"{CleaningFixture.SourceFolder}\Lib\obj", "outsideAllowedRoot");
        Assert.False(Directory.Exists(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\bin")));
    }

    [Fact]
    public async Task ALinkInsideAPlannedFolderIsRemovedWithoutTouchingItsTargetAsync()
    {
        await PlanAsync();
        string link = fixture.Folder.CreateJunction($@"{CleaningFixture.SourceFolder}\App\bin\escape", fixture.Machine.JunctionTarget);

        (AgentExitCode exitCode, JsonElement run) = await ApplyAsync();

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.False(new DirectoryInfo(link).Exists);
        Assert.False(Directory.Exists(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\bin")));
        Assert.True(File.Exists(Path.Join(fixture.Machine.JunctionTarget, "big.bin")));
        JsonElement appBin = Assert.Single(run.GetProperty("deleted").EnumerateArray(), item => item.GetProperty("path").GetString()!.EndsWith(@"App\bin", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, appBin.GetProperty("linkCount").GetInt64());
        Assert.Equal(1, appBin.GetProperty("fileCount").GetInt64());
    }

    [Fact]
    public async Task APlannedFolderReplacedByALinkIsNeverFollowedAsync()
    {
        await PlanAsync();
        string work = fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\work");
        Directory.Delete(work, true);
        fixture.Folder.CreateJunction($@"{CleaningFixture.TempFolder}\work", fixture.Machine.JunctionTarget);

        (AgentExitCode exitCode, _) = await ApplyAsync();

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(Path.Join(fixture.Machine.JunctionTarget, "big.bin")));
        Assert.True(Directory.Exists(fixture.Machine.JunctionTarget));
    }

    [Fact]
    public async Task BuildOutputIsKeptWhenItsProjectFileIsGoneAsync()
    {
        await PlanAsync();
        File.Delete(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Lib\Lib.csproj"));

        (AgentExitCode exitCode, JsonElement run) = await ApplyAsync();

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Lib\obj\project.assets.json")));
        AssertSkipped(run, $@"{CleaningFixture.SourceFolder}\Lib\obj", "noProjectFile");
        Assert.False(Directory.Exists(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\obj")));
    }

    [Fact]
    public async Task AFileInUseIsSkippedAndRecordedAndTheRestIsDeletedAsync()
    {
        await PlanAsync();
        string inUse = fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\obj\project.assets.json");
        AgentExitCode exitCode;
        JsonElement run;

        using (FileStream stream = new FileStream(inUse, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            (exitCode, run) = await ApplyAsync();
        }

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(inUse));
        AssertSkipped(run, $@"{CleaningFixture.SourceFolder}\App\obj\project.assets.json", "inUse");
        Assert.False(File.Exists(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\bin\Debug\App.dll")));
        Assert.False(File.Exists(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Lib\obj\project.assets.json")));
        Assert.False(File.Exists(fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\download.tmp")));
    }

    [Fact]
    public async Task TemporaryFilesNewerThan24HoursAreLeftAloneAtDeletionTimeAsync()
    {
        await PlanAsync();

        // Between planning and applying: a new file appears in a planned folder, a
        // planned file is written to, and another is copied in (a new creation time).
        string newFile = fixture.Folder.WriteText($@"{CleaningFixture.TempFolder}\work\new.txt", "new");
        string written = fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\download.tmp");
        string copied = fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\work\nested\old.bin");
        File.SetLastWriteTimeUtc(written, fixture.Time.GetUtcNow().AddHours(-23).UtcDateTime);
        File.SetCreationTimeUtc(copied, fixture.Time.GetUtcNow().AddMinutes(-5).UtcDateTime);

        (AgentExitCode exitCode, JsonElement run) = await ApplyAsync();

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(newFile));
        Assert.True(File.Exists(written));
        Assert.True(File.Exists(copied));
        Assert.False(File.Exists(fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\work\old.log")));
        AssertSkipped(run, $@"{CleaningFixture.TempFolder}\work\new.txt", "tooRecent");
        AssertSkipped(run, $@"{CleaningFixture.TempFolder}\download.tmp", "tooRecent");
        AssertSkipped(run, $@"{CleaningFixture.TempFolder}\work\nested\old.bin", "tooRecent");
    }

    [Theory]
    [InlineData(599, AgentExitCode.Success)]
    [InlineData(601, AgentExitCode.PlanRejected)]
    public async Task APlanOlderThanTenMinutesIsRefusedAsync(int ageInSeconds, AgentExitCode expectedExitCode)
    {
        await PlanAsync();
        HashSet<string> before = fixture.ListFiles();
        fixture.Time.Advance(TimeSpan.FromSeconds(ageInSeconds));

        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply"], console);

        Assert.Equal(expectedExitCode, exitCode);

        if (expectedExitCode == AgentExitCode.PlanRejected)
        {
            Assert.Equal(before, fixture.ListFiles());
            using JsonDocument document = JsonDocument.Parse(console.OutputText);
            Assert.Equal("refused", document.RootElement.GetProperty("outcome").GetString());
            Assert.Empty(document.RootElement.GetProperty("deleted").EnumerateArray());
        }
        else
        {
            Assert.NotEqual(before, fixture.ListFiles());
        }
    }

    [Fact]
    public async Task ApplyingWithoutASavedPlanIsRefusedAsync()
    {
        HashSet<string> before = fixture.ListFiles();
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply"], console);

        Assert.Equal(AgentExitCode.PlanRejected, exitCode);
        Assert.Equal(before, fixture.ListFiles());
    }

    [Fact]
    public async Task AnEditedPlanCannotReachOutsideTheSafeRootsAsync()
    {
        string planId = await PlanAsync();
        string outsideFile = Path.Join(fixture.Machine.JunctionTarget, "big.bin");
        string windowsFile = fixture.Folder.PathOf(@"Windows\Installer\1a2b3c.msi");
        string tempRoot = fixture.Folder.PathOf(CleaningFixture.TempFolder);
        string planPath = Path.Join(fixture.AppDataRoot, "plans", $"{planId}.json");
        JsonNode plan = JsonNode.Parse(await File.ReadAllTextAsync(planPath, TestContext.Current.CancellationToken))!;
        JsonArray items = plan["items"]!.AsArray();

        // An entry claiming a root of its own, one whose path leaves the temp root, and a
        // build output entry that is not a bin or obj folder.
        items.Add(CreateItem("temporaryEntry", "temporaryFiles", outsideFile, fixture.Machine.JunctionTarget));
        items.Add(CreateItem("temporaryEntry", "temporaryFiles", outsideFile, tempRoot));
        items.Add(CreateItem("buildOutputFolder", "buildOutput", fixture.Folder.PathOf(@"Windows\Installer"), fixture.Folder.PathOf("Windows")));
        items.Add(CreateItem("cacheEntry", "nuGetCache", windowsFile, fixture.Folder.PathOf(@"Windows\Installer")));

        // The newer temporary folder kinds claiming roots that are not theirs, and the
        // component store's cleanup pointed at another Windows folder.
        items.Add(CreateItem("temporaryEntry", "windowsTemporaryFiles", windowsFile, fixture.Folder.PathOf(@"Windows\Installer")));
        items.Add(CreateItem("temporaryEntry", "otherUsersTemporaryFiles", fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\fresh.tmp"), tempRoot));
        items.Add(CreateItem("temporaryEntry", "temporaryFiles", fixture.Folder.PathOf($@"{CleaningFixture.BobTempFolder}\fresh.tmp"), fixture.Folder.PathOf(CleaningFixture.BobTempFolder)));
        items.Add(CreateItem("componentStoreCleanup", "componentStore", fixture.Folder.PathOf(@"Windows\Installer"), fixture.Folder.PathOf("Windows")));
        await File.WriteAllTextAsync(planPath, plan.ToJsonString(), TestContext.Current.CancellationToken);

        (AgentExitCode exitCode, JsonElement run) = await ApplyAsync();

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(outsideFile));
        Assert.True(File.Exists(windowsFile));
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\fresh.tmp")));
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{CleaningFixture.BobTempFolder}\fresh.tmp")));
        Assert.Equal(8, run.GetProperty("skipped").EnumerateArray().Count(skip => skip.GetProperty("reason").GetString() == "notAllowed"));
        Assert.Equal(0, fixture.Machine.ComponentStoreCleaner.RunCount);
    }

    [Theory]
    [InlineData("clean storage --apply --plan")]
    [InlineData("clean storage --plan --apply")]
    [InlineData("clean storage --apply --build-root C:\\")]
    [InlineData("clean storage --apply not-a-plan-id")]
    [InlineData("clean storage --apply 0123456789abcdef0123456789abcdef extra")]
    public async Task AMalformedApplyCommandIsAUsageErrorAndDeletesNothingAsync(string commandLine)
    {
        await PlanAsync();
        HashSet<string> before = fixture.ListFiles();
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(commandLine.Split(' '), console);

        Assert.Equal(AgentExitCode.UsageError, exitCode);
        Assert.Equal(before, fixture.ListFiles());
    }
    #endregion

    #region Private Methods
    private async Task<string> PlanAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--plan"], console);
        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        return document.RootElement.GetProperty("id").GetString()!;
    }

    private async Task<(AgentExitCode ExitCode, JsonElement Run)> ApplyAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply"], console);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        return (exitCode, document.RootElement.Clone());
    }

    private void AssertSkipped(JsonElement run, string relativePath, string reason)
    {
        string path = fixture.Folder.PathOf(relativePath);
        Assert.Contains(run.GetProperty("skipped").EnumerateArray(), skip => string.Equals(skip.GetProperty("path").GetString(), path, StringComparison.OrdinalIgnoreCase) && skip.GetProperty("reason").GetString() == reason);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion

    #region Static Methods
    private static JsonObject CreateItem(string kind, string category, string path, string allowedRoot)
    {
        return new JsonObject
        {
            ["kind"] = kind,
            ["category"] = category,
            ["path"] = path,
            ["allowedRoot"] = allowedRoot,
            ["resolvedAllowedRoot"] = FinalPath.Resolve(allowedRoot),
            ["isFolder"] = Directory.Exists(path),
            ["isLink"] = false,
            ["sizeOnDisk"] = 4096,
            ["fileCount"] = 1
        };
    }
    #endregion
}
