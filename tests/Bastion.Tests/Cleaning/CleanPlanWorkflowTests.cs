using System.Text.Json;
using Bastion.Agent.Enums;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Cleaning;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// "clean storage --plan": the list of exactly what a clean would delete, built from the
/// safe findings only (build output, the NuGet HTTP cache, and files older than 24 hours in
/// the current user's, other accounts' and Windows' temporary folders), with its total
/// size. The component store's cleanup is never in a plan unless asked for. Planning
/// deletes nothing and is the default.
/// </summary>
public sealed class CleanPlanWorkflowTests : IDisposable
{
    #region Static Fields
    private static readonly string[] SafeCategories = ["buildOutput", "nuGetCache", "temporaryFiles", "windowsTemporaryFiles", "otherUsersTemporaryFiles"];
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    #region Public Methods
    [Fact]
    public async Task ThePlanListsExactlyTheSafeItemsWithTheirTotalAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--plan"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        JsonElement plan = document.RootElement;
        List<JsonElement> items = plan.GetProperty("items").EnumerateArray().ToList();

        List<string> planned = items.Select(item => $"{item.GetProperty("kind").GetString()} {item.GetProperty("path").GetString()}").Order(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> expected =
        [
            $"buildOutputFolder {fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\bin")}",
            $"buildOutputFolder {fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\obj")}",
            $"buildOutputFolder {fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Lib\obj")}",
            $"cacheEntry {fixture.Folder.PathOf($@"{CleaningFixture.HttpCacheFolder}\feed")}",
            $"temporaryEntry {fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\download.tmp")}",
            $"temporaryEntry {fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\work")}",
            $"temporaryEntry {fixture.Folder.PathOf($@"{CleaningFixture.BobTempFolder}\old.tmp")}",
            $"temporaryEntry {fixture.Folder.PathOf($@"{CleaningFixture.WindowsTempFolder}\setup.log")}"
        ];
        Assert.Equal(expected.Order(StringComparer.OrdinalIgnoreCase), planned);

        Assert.Equal(items.Sum(item => item.GetProperty("sizeOnDisk").GetInt64()), plan.GetProperty("totalSizeOnDisk").GetInt64());
        Assert.Equal(items.Sum(item => item.GetProperty("fileCount").GetInt64()), plan.GetProperty("totalFileCount").GetInt64());
        Assert.True(plan.GetProperty("totalSizeOnDisk").GetInt64() > 0);

        JsonElement work = Assert.Single(items, item => item.GetProperty("path").GetString()!.EndsWith(@"Temp\work", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, work.GetProperty("fileCount").GetInt64());
        Assert.True(work.GetProperty("isFolder").GetBoolean());
        Assert.Equal(fixture.Folder.PathOf(CleaningFixture.TempFolder), work.GetProperty("allowedRoot").GetString());
        Assert.Equal(FinalPath.Resolve(fixture.Folder.PathOf(CleaningFixture.TempFolder)), work.GetProperty("resolvedAllowedRoot").GetString());

        JsonElement bin = Assert.Single(items, item => item.GetProperty("path").GetString()!.EndsWith(@"App\bin", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App"), bin.GetProperty("allowedRoot").GetString());
    }

    [Fact]
    public async Task NothingMarkedReviewOrProtectedOrTooRecentIsPlannedAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        await fixture.RunAgentAsync(["clean", "storage", "--plan"], console);

        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        List<string> paths = document.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("path").GetString()!).ToList();
        string[] forbidden =
        [
            @"Users\alice\.nuget",
            $@"{CleaningFixture.BobTempFolder}\fresh.tmp",
            @"Windows\WinSxS",
            @"Windows\Installer",
            $@"{CleaningFixture.WindowsTempFolder}\fresh.log",
            "ProgramData",
            @"Users\alice\.android",
            @"Users\alice\AppData\Local\Android",
            "Hyper-V",
            "VMware",
            "Steam",
            $@"{CleaningFixture.TempFolder}\fresh.tmp",
            $@"{CleaningFixture.TempFolder}\linked",
            $@"{CleaningFixture.SourceFolder}\Linked",
            $@"{CleaningFixture.SourceFolder}\NoProject"
        ];

        foreach (string path in paths)
        {
            Assert.DoesNotContain(forbidden, prefix => path.StartsWith(fixture.Folder.PathOf(prefix), StringComparison.OrdinalIgnoreCase));
        }

        Assert.All(document.RootElement.GetProperty("items").EnumerateArray(), item => Assert.Contains(item.GetProperty("category").GetString(), SafeCategories));
        Assert.DoesNotContain(document.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("kind").GetString() == "componentStoreCleanup");
    }

    [Fact]
    public async Task PlanningDeletesNothingAsync()
    {
        HashSet<string> before = fixture.ListFiles();
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--plan"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.Equal(before, fixture.ListFiles());
    }

    [Fact]
    public async Task PlanningIsTheDefaultAndTheSavedPlanCanBeFoundByItsIdAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        string id = document.RootElement.GetProperty("id").GetString()!;
        Assert.Matches("^[0-9a-f]{32}$", id);
        Assert.Equal(fixture.Time.GetUtcNow(), document.RootElement.GetProperty("createdAt").GetDateTimeOffset());

        CleanPlanStore store = new CleanPlanStore(fixture.AppData, TestResets.SetAside());
        Assert.Equal(id, store.Load(id)?.Id);
        Assert.Equal(id, store.LoadLatest()?.Id);
        Assert.Equal(document.RootElement.GetProperty("items").GetArrayLength(), store.Load(id)!.Items.Count);
    }

    [Theory]
    [InlineData("clean")]
    [InlineData("clean disks")]
    [InlineData("clean storage --plan --apply")]
    [InlineData("clean storage --build-root")]
    [InlineData("clean storage --unknown")]
    public async Task AMalformedCleanCommandIsAUsageErrorAndDeletesNothingAsync(string commandLine)
    {
        HashSet<string> before = fixture.ListFiles();
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(commandLine.Split(' '), console);

        Assert.Equal(AgentExitCode.UsageError, exitCode);
        Assert.Empty(console.OutputText);
        Assert.Equal(before, fixture.ListFiles());
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion
}
