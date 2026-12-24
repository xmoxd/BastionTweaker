using System.Text.Json;
using System.Text.Json.Nodes;
using Bastion.Agent.Enums;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Cleaning;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// The protected-folder rule from the storage scan (Windows\Installer, ProgramData\Package
/// Cache, the component store) is enforced by the deletion code itself, not only by the
/// findings: whatever a deleter is handed, it never deletes inside a protected folder.
/// </summary>
public sealed class ProtectedFolderDeletionTests : IDisposable
{
    #region Constants
    private const string PackageCacheHttpCache = @"ProgramData\Package Cache\nuget-http";
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    #region Public Methods
    [Fact]
    public void TheDeleterSkipsProtectedFoldersEvenInsideWhatItIsAskedToDelete()
    {
        HandleDeleter deleter = new HandleDeleter(new ProtectedStoragePolicy(fixture.Locations).Folders, new ExclusionList([]));
        List<CleanSkip> skipped = [];
        DeleteTarget target = new DeleteTarget { Path = fixture.Folder.PathOf("Windows"), ResolvedRoot = FinalPath.Resolve(fixture.Folder.Root) };

        CleanDeletion deletion = deleter.Delete(target, CleanItemKind.TemporaryEntry, skipped);

        Assert.True(File.Exists(fixture.Folder.PathOf(@"Windows\Installer\1a2b3c.msi")));
        Assert.True(File.Exists(fixture.Folder.PathOf(@"Windows\WinSxS\amd64_component_1\component.dll")));
        Assert.Contains(skipped, skip => skip.Reason == CleanSkipReason.Protected && string.Equals(skip.Path, fixture.Folder.PathOf(@"Windows\Installer"), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(skipped, skip => skip.Reason == CleanSkipReason.Protected && string.Equals(skip.Path, fixture.Folder.PathOf(@"Windows\WinSxS"), StringComparison.OrdinalIgnoreCase));
        Assert.False(deletion.Removed);

        // The deleter did run: what is not protected is gone.
        Assert.False(File.Exists(fixture.Folder.PathOf(@"Windows\Temp\setup.log")));
    }

    [Theory]
    [InlineData(@"Windows\Installer\1a2b3c.msi")]
    [InlineData(@"ProgramData\Package Cache\{0000-1111}\setup.exe")]
    [InlineData(@"ProgramData\Package Cache")]
    public void TheDeleterNeverDeletesAProtectedEntryHandedToItDirectly(string relativePath)
    {
        HandleDeleter deleter = new HandleDeleter(new ProtectedStoragePolicy(fixture.Locations).Folders, new ExclusionList([]));
        List<CleanSkip> skipped = [];
        string path = fixture.Folder.PathOf(relativePath);
        DeleteTarget target = new DeleteTarget { Path = path, ResolvedRoot = FinalPath.Resolve(fixture.Folder.Root) };

        CleanDeletion deletion = deleter.Delete(target, CleanItemKind.CacheEntry, skipped);

        Assert.True(Path.Exists(path));
        Assert.Equal(0, deletion.FileCount + deletion.FolderCount);
        CleanSkip skip = Assert.Single(skipped);
        Assert.Equal(CleanSkipReason.Protected, skip.Reason);
    }

    [Fact]
    public async Task ACacheInsideAProtectedFolderIsNeitherPlannedNorDeletedAsync()
    {
        // The NuGet tooling reports an HTTP cache inside ProgramData\Package Cache. The
        // scan marks it protected, so the plan leaves it out; a plan edited to include it
        // still passes the root check, and only the deleter's own rule stops it.
        string cachedFile = fixture.Folder.CreateFile($@"{PackageCacheHttpCache}\feed\index.json", 6_000);
        fixture.MakeOld($@"{PackageCacheHttpCache}\feed\index.json");
        string httpCache = fixture.Folder.PathOf(PackageCacheHttpCache);
        fixture.NuGetLocator = new FixedNuGetLocator([new NuGetCacheLocation { Name = "http-cache", Path = httpCache }]);

        using StringAgentConsole planConsole = new StringAgentConsole();
        Assert.Equal(AgentExitCode.Success, await fixture.RunAgentAsync(["clean", "storage", "--plan"], planConsole));
        JsonNode plan = JsonNode.Parse(planConsole.OutputText)!;
        Assert.DoesNotContain(plan["items"]!.AsArray(), item => item!["path"]!.GetValue<string>().StartsWith(httpCache, StringComparison.OrdinalIgnoreCase));

        string planPath = Path.Join(fixture.AppDataRoot, "plans", $"{plan["id"]!.GetValue<string>()}.json");
        plan["items"]!.AsArray().Add(new JsonObject
        {
            ["kind"] = "cacheEntry",
            ["category"] = "nuGetCache",
            ["path"] = Path.Join(httpCache, "feed"),
            ["allowedRoot"] = httpCache,
            ["resolvedAllowedRoot"] = FinalPath.Resolve(httpCache),
            ["isFolder"] = true,
            ["isLink"] = false,
            ["sizeOnDisk"] = 8192,
            ["fileCount"] = 1
        });
        await File.WriteAllTextAsync(planPath, plan.ToJsonString(), TestContext.Current.CancellationToken);

        using StringAgentConsole applyConsole = new StringAgentConsole();
        AgentExitCode exitCode = await fixture.RunAgentAsync(["clean", "storage", "--apply"], applyConsole);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.True(File.Exists(cachedFile));
        using JsonDocument run = JsonDocument.Parse(applyConsole.OutputText);
        Assert.Contains(run.RootElement.GetProperty("skipped").EnumerateArray(), skip => skip.GetProperty("reason").GetString() == "protected");
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion
}
