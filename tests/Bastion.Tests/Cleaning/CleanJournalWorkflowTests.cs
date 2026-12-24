using System.Text.Json;
using Bastion.Agent.Enums;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// The journal: every clean run, planned, applied or refused, writes one record to the
/// "journal" folder of Bastion's data folder with its time, its plan, what it deleted,
/// what it skipped and why, and the bytes it freed. "journal list" prints past runs.
/// </summary>
public sealed class CleanJournalWorkflowTests : IDisposable
{
    #region Constants
    private const string JournalFolderName = "journal";
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    #region Public Methods
    [Fact]
    public async Task EveryRunWritesOneRecordWithWhatItDidAsync()
    {
        DateTimeOffset planTime = fixture.Time.GetUtcNow();
        string planId = await RunForIdAsync(["clean", "storage", "--plan"]);
        fixture.Time.Advance(TimeSpan.FromMinutes(1));
        DateTimeOffset applyTime = fixture.Time.GetUtcNow();
        string inUse = fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\App\obj\project.assets.json");

        using (FileStream stream = new FileStream(inUse, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await RunAsync(["clean", "storage", "--apply"]);
        }

        fixture.Time.Advance(TimeSpan.FromMinutes(1));
        await RunAsync(["clean", "storage", "--apply", planId]);
        fixture.Time.Advance(TimeSpan.FromMinutes(20));
        await RunAsync(["clean", "storage", "--apply", planId]);

        List<JsonElement> records = ReadRecords();
        Assert.Equal(4, records.Count);

        JsonElement planned = records[0];
        Assert.Equal("plan", planned.GetProperty("mode").GetString());
        Assert.Equal("planned", planned.GetProperty("outcome").GetString());
        Assert.Equal(planTime, planned.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(planId, planned.GetProperty("planId").GetString());
        Assert.Equal(8, planned.GetProperty("plan").GetProperty("items").GetArrayLength());
        Assert.Empty(planned.GetProperty("deleted").EnumerateArray());
        Assert.Equal(0, planned.GetProperty("bytesFreed").GetInt64());

        JsonElement applied = records[1];
        Assert.Equal("apply", applied.GetProperty("mode").GetString());
        Assert.Equal("completed", applied.GetProperty("outcome").GetString());
        Assert.Equal(applyTime, applied.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(planId, applied.GetProperty("plan").GetProperty("id").GetString());
        Assert.Contains(applied.GetProperty("deleted").EnumerateArray(), item => string.Equals(item.GetProperty("path").GetString(), fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\download.tmp"), StringComparison.OrdinalIgnoreCase));
        JsonElement skip = Assert.Single(applied.GetProperty("skipped").EnumerateArray());
        Assert.Equal(inUse, skip.GetProperty("path").GetString(), ignoreCase: true);
        Assert.Equal("inUse", skip.GetProperty("reason").GetString());
        Assert.False(string.IsNullOrEmpty(skip.GetProperty("detail").GetString()));
        Assert.True(applied.GetProperty("bytesFreed").GetInt64() > 0);
        Assert.Equal(applied.GetProperty("deleted").EnumerateArray().Sum(item => item.GetProperty("bytesFreed").GetInt64()), applied.GetProperty("bytesFreed").GetInt64());

        // Applying the same plan again finds the in-use file, now free, and nothing else.
        JsonElement second = records[2];
        Assert.Equal("completed", second.GetProperty("outcome").GetString());
        Assert.Single(second.GetProperty("deleted").EnumerateArray());

        JsonElement refused = records[3];
        Assert.Equal("refused", refused.GetProperty("outcome").GetString());
        Assert.False(string.IsNullOrEmpty(refused.GetProperty("message").GetString()));
        Assert.Empty(refused.GetProperty("deleted").EnumerateArray());
    }

    [Fact]
    public async Task ApplyingWithoutAPlanIsRecordedAsRefusedAsync()
    {
        await RunAsync(["clean", "storage", "--apply"]);

        JsonElement record = Assert.Single(ReadRecords());
        Assert.Equal("apply", record.GetProperty("mode").GetString());
        Assert.Equal("refused", record.GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task JournalListPrintsPastRunsNewestFirstAsync()
    {
        string planId = await RunForIdAsync(["clean", "storage", "--plan"]);
        fixture.Time.Advance(TimeSpan.FromMinutes(1));
        string applyId = await RunForIdAsync(["clean", "storage", "--apply"]);
        await File.WriteAllTextAsync(Path.Join(fixture.AppData.GetFolder(JournalFolderName), "broken.json"), "{ not json", TestContext.Current.CancellationToken);

        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["journal", "list"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        List<JsonElement> runs = document.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, runs.Count);

        Assert.Equal(applyId, runs[0].GetProperty("id").GetString());
        Assert.Equal("apply", runs[0].GetProperty("mode").GetString());
        Assert.Equal("completed", runs[0].GetProperty("outcome").GetString());
        Assert.Equal(planId, runs[0].GetProperty("planId").GetString());
        Assert.Equal(CleaningFixture.PlannedFiles.Length, runs[0].GetProperty("deletedFileCount").GetInt64());
        Assert.Equal(0, runs[0].GetProperty("skippedCount").GetInt32());
        Assert.True(runs[0].GetProperty("bytesFreed").GetInt64() > 0);

        Assert.Equal("plan", runs[1].GetProperty("mode").GetString());
        Assert.Equal(planId, runs[1].GetProperty("planId").GetString());
        Assert.Equal(8, runs[1].GetProperty("itemCount").GetInt32());
        Assert.True(runs[1].GetProperty("startedAt").GetDateTimeOffset() < runs[0].GetProperty("startedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task AnEmptyJournalListsNothingAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["journal", "list"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        Assert.Equal(0, document.RootElement.GetArrayLength());
    }

    [Theory]
    [InlineData("journal")]
    [InlineData("journal show")]
    [InlineData("journal list --all")]
    public async Task AMalformedJournalCommandIsAUsageErrorAsync(string commandLine)
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(commandLine.Split(' '), console);

        Assert.Equal(AgentExitCode.UsageError, exitCode);
        Assert.Empty(console.OutputText);
    }
    #endregion

    #region Private Methods
    private async Task RunAsync(string[] arguments)
    {
        using StringAgentConsole console = new StringAgentConsole();
        await fixture.RunAgentAsync(arguments, console);
    }

    private async Task<string> RunForIdAsync(string[] arguments)
    {
        using StringAgentConsole console = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(arguments, console);
        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        return document.RootElement.GetProperty("id").GetString()!;
    }

    /// <summary>
    /// Reads every journal record, oldest first.
    /// </summary>
    private List<JsonElement> ReadRecords()
    {
        string folder = Path.Join(fixture.AppDataRoot, JournalFolderName);

        if (!Directory.Exists(folder))
            return [];

        return Directory.EnumerateFiles(folder, "*.json")
            .Select(path => JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone())
            .OrderBy(record => record.GetProperty("startedAt").GetDateTimeOffset())
            .ToList();
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion
}
