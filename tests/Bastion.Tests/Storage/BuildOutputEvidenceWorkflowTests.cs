using System.Text.Json;
using Bastion.Agent.Enums;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Storage;

/// <summary>
/// A bin or obj folder is safe build output only with evidence that a build made it: the
/// obj folder holds project.assets.json or a *.nuget.g.props file, and a bin folder counts
/// only when such an obj folder sits beside it. Anything else is "review", stays out of
/// the plan, and the evidence is checked again when the folder is deleted.
/// </summary>
public sealed class BuildOutputEvidenceWorkflowTests : IDisposable
{
    #region Constants
    private const string VerifiedKey = "Storage_Build_Output";
    private const string UnverifiedKey = "Storage_Build_OutputUnverified";
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    public BuildOutputEvidenceWorkflowTests()
    {
        // Legacy: a project with a bin folder and no obj folder at all.
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\Legacy\Legacy.csproj", "<Project />");
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Legacy\bin\Legacy.dll", 3_000);

        // Bare: an obj folder without restore files, and a bin folder beside it.
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\Bare\Bare.csproj", "<Project />");
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Bare\obj\notes.txt", 1_000);
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Bare\bin\Bare.dll", 3_000);

        // Props: only the NuGet props file as evidence, which is enough.
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\Props\Props.csproj", "<Project />");
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Props\obj\Props.csproj.nuget.g.props", 1_000);
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Props\bin\Props.dll", 3_000);
    }

    #region Public Methods
    [Fact]
    public async Task BuildOutputWithoutRestoreEvidenceIsMarkedForReviewAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["scan", "storage"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        Dictionary<string, JsonElement> findings = document.RootElement.GetProperty("findings").EnumerateArray()
            .Where(finding => finding.GetProperty("category").GetString() == "buildOutput")
            .ToDictionary(finding => finding.GetProperty("path").GetString()!, StringComparer.OrdinalIgnoreCase);

        AssertFinding(findings, @"App\bin", "safe", VerifiedKey);
        AssertFinding(findings, @"App\obj", "safe", VerifiedKey);
        AssertFinding(findings, @"Lib\obj", "safe", VerifiedKey);
        AssertFinding(findings, @"Props\bin", "safe", VerifiedKey);
        AssertFinding(findings, @"Props\obj", "safe", VerifiedKey);
        AssertFinding(findings, @"Legacy\bin", "review", UnverifiedKey);
        AssertFinding(findings, @"Bare\bin", "review", UnverifiedKey);
        AssertFinding(findings, @"Bare\obj", "review", UnverifiedKey);
        Assert.Equal(8, findings.Count);
    }

    [Fact]
    public async Task ThePlanLeavesOutBuildOutputWithoutEvidenceAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--plan"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        List<string> planned = document.RootElement.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("kind").GetString() == "buildOutputFolder")
            .Select(item => item.GetProperty("path").GetString()!)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        string[] expected = [@"App\bin", @"App\obj", @"Lib\obj", @"Props\bin", @"Props\obj"];
        Assert.Equal(expected.Select(SourcePath).Order(StringComparer.OrdinalIgnoreCase), planned);
    }

    [Fact]
    public async Task EvidenceIsCheckedAgainWhenTheFolderIsDeletedAsync()
    {
        using StringAgentConsole planConsole = new StringAgentConsole();
        Assert.Equal(AgentExitCode.Success, await fixture.RunAgentAsync(["clean", "storage", "--plan"], planConsole));

        // After planning, App's restore file is replaced by an unrelated file: neither
        // App\obj nor the App\bin beside it is proven build output any more.
        File.Delete(SourcePath(@"App\obj\project.assets.json"));
        File.WriteAllText(SourcePath(@"App\obj\other.txt"), "other");

        using StringAgentConsole applyConsole = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply"], applyConsole);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(SourcePath(@"App\bin\Debug\App.dll")));
        Assert.True(File.Exists(SourcePath(@"App\obj\other.txt")));
        Assert.False(Directory.Exists(SourcePath(@"Lib\obj")));
        Assert.False(Directory.Exists(SourcePath(@"Props\bin")));

        using JsonDocument run = JsonDocument.Parse(applyConsole.OutputText);
        List<string> skipped = run.RootElement.GetProperty("skipped").EnumerateArray()
            .Where(skip => skip.GetProperty("reason").GetString() == "noBuildEvidence")
            .Select(skip => skip.GetProperty("path").GetString()!)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        Assert.Equal([SourcePath(@"App\bin"), SourcePath(@"App\obj")], skipped);
    }
    #endregion

    #region Private Methods
    private string SourcePath(string relativePath)
    {
        return fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\{relativePath}");
    }

    private void AssertFinding(Dictionary<string, JsonElement> findings, string relativePath, string safety, string explanationKey)
    {
        Assert.True(findings.TryGetValue(SourcePath(relativePath), out JsonElement finding), $"No finding for {relativePath}.");
        Assert.Equal(safety, finding.GetProperty("safety").GetString());
        Assert.Equal(explanationKey, finding.GetProperty("explanationKey").GetString());
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion
}
