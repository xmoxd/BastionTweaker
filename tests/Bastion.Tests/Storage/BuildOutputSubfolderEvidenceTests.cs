using System.Text.Json;
using Bastion.Agent.Enums;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Storage;

/// <summary>
/// Restore evidence may also sit one folder down, in obj\&lt;name&gt;\, as some project
/// layouts arrange it. Nothing deeper counts, a linked subfolder proves nothing, and the
/// same check runs again when the folder is deleted.
/// </summary>
public sealed class BuildOutputSubfolderEvidenceTests : IDisposable
{
    #region Constants
    private const string VerifiedKey = "Storage_Build_Output";
    private const string UnverifiedKey = "Storage_Build_OutputUnverified";
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    public BuildOutputSubfolderEvidenceTests()
    {
        // Nested: the restore file sits in obj\Nested\, one level down.
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\Nested\Nested.csproj", "<Project />");
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Nested\obj\Nested\project.assets.json", 1_000);
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Nested\bin\Nested.dll", 3_000);

        // Deep: two levels down, which does not count.
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\Deep\Deep.csproj", "<Project />");
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Deep\obj\x64\Debug\project.assets.json", 1_000);
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\Deep\bin\Deep.dll", 3_000);

        // LinkedRestore: obj\Linked is a junction to a folder that holds a restore file.
        string elsewhere = fixture.Folder.CreateFolder(@"Elsewhere\restore");
        fixture.Folder.CreateFile(@"Elsewhere\restore\Linked.csproj.nuget.g.props", 1_000);
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\LinkedRestore\LinkedRestore.csproj", "<Project />");
        fixture.Folder.CreateFolder($@"{CleaningFixture.SourceFolder}\LinkedRestore\obj");
        fixture.Folder.CreateJunction($@"{CleaningFixture.SourceFolder}\LinkedRestore\obj\Linked", elsewhere);
        fixture.Folder.CreateFile($@"{CleaningFixture.SourceFolder}\LinkedRestore\bin\LinkedRestore.dll", 3_000);
    }

    #region Public Methods
    [Fact]
    public async Task EvidenceOneFolderDownCountsAndNothingDeeperDoesAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await fixture.RunAgentAsync(["scan", "storage"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        Dictionary<string, JsonElement> findings = document.RootElement.GetProperty("findings").EnumerateArray()
            .Where(finding => finding.GetProperty("category").GetString() == "buildOutput")
            .ToDictionary(finding => finding.GetProperty("path").GetString()!, StringComparer.OrdinalIgnoreCase);

        AssertFinding(findings, @"Nested\bin", "safe", VerifiedKey);
        AssertFinding(findings, @"Nested\obj", "safe", VerifiedKey);
        AssertFinding(findings, @"Deep\bin", "review", UnverifiedKey);
        AssertFinding(findings, @"Deep\obj", "review", UnverifiedKey);
        AssertFinding(findings, @"LinkedRestore\bin", "review", UnverifiedKey);
        AssertFinding(findings, @"LinkedRestore\obj", "review", UnverifiedKey);
    }

    [Fact]
    public async Task SubfolderEvidenceIsCheckedAgainWhenTheFolderIsDeletedAsync()
    {
        using StringAgentConsole planConsole = new StringAgentConsole();
        Assert.Equal(AgentExitCode.Success, await fixture.RunAgentAsync(["clean", "storage", "--plan"], planConsole));

        using (JsonDocument plan = JsonDocument.Parse(planConsole.OutputText))
        {
            List<string> planned = plan.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("path").GetString()!).ToList();
            Assert.Contains(SourcePath(@"Nested\bin"), planned, StringComparer.OrdinalIgnoreCase);
            Assert.Contains(SourcePath(@"Nested\obj"), planned, StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain(SourcePath(@"Deep\bin"), planned, StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain(SourcePath(@"LinkedRestore\bin"), planned, StringComparer.OrdinalIgnoreCase);
        }

        // After planning, the nested restore file is gone: Nested is no longer proven.
        File.Delete(SourcePath(@"Nested\obj\Nested\project.assets.json"));

        using StringAgentConsole applyConsole = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply"], applyConsole);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(SourcePath(@"Nested\bin\Nested.dll")));
        Assert.True(Directory.Exists(SourcePath(@"Nested\obj\Nested")));

        using JsonDocument run = JsonDocument.Parse(applyConsole.OutputText);
        List<string> skipped = run.RootElement.GetProperty("skipped").EnumerateArray()
            .Where(skip => skip.GetProperty("reason").GetString() == "noBuildEvidence")
            .Select(skip => skip.GetProperty("path").GetString()!)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        Assert.Equal([SourcePath(@"Nested\bin"), SourcePath(@"Nested\obj")], skipped);
    }
    #endregion

    #region Private Methods
    private string SourcePath(string relativePath)
    {
        return fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\{relativePath}");
    }

    private void AssertFinding(Dictionary<string, JsonElement> findings, string relativePath, string safety, string explanationKey)
    {
        Assert.True(findings.TryGetValue(SourcePath(relativePath), out JsonElement finding), $"No finding for {relativePath}. Found: {string.Join(", ", findings.Keys)}");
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
