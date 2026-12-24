using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// Quick, Full and Custom cleans through the app's engine, against seeded NuGet package
/// versions and a project whose bin folder has no restore evidence.
///
/// - used.lib 1.0.0 is old but App's project.assets.json refers to it: never suggested;
/// - old.unused 2.0.0 is unused and every file is 100 days old: Full mode cleans it;
/// - fresh.unused 3.0.0 is unused, written 100 days ago but extracted today, so its creation
///   time is new: not suggested, because last-access times are never read and both other
///   times count;
/// - Orphan\bin has a project file but no restore evidence: only Custom mode can clean it,
///   when ticked.
/// </summary>
public sealed class CleanModesWorkflowTests : IDisposable
{
    #region Constants
    private const string Packages = @"Users\alice\.nuget\packages";
    private const string UsedFile = $@"{Packages}\used.lib\1.0.0\lib\used.dll";
    private const string OldUnusedFile = $@"{Packages}\old.unused\2.0.0\lib\old.dll";
    private const string FreshUnusedFile = $@"{Packages}\fresh.unused\3.0.0\lib\fresh.dll";
    private const string OrphanBinFile = $@"{CleaningFixture.SourceFolder}\Orphan\bin\Debug\Orphan.dll";
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    public CleanModesWorkflowTests()
    {
        DateTime longAgo = fixture.Time.GetUtcNow().AddDays(-100).UtcDateTime;

        foreach (string file in new[] { UsedFile, OldUnusedFile, FreshUnusedFile })
        {
            fixture.Folder.CreateFile(file, 20_000);
            File.SetLastWriteTimeUtc(fixture.Folder.PathOf(file), longAgo);
            File.SetCreationTimeUtc(fixture.Folder.PathOf(file), longAgo);
        }

        // Extracted today from a package whose entries carry old times.
        File.SetCreationTimeUtc(fixture.Folder.PathOf(FreshUnusedFile), fixture.Time.GetUtcNow().UtcDateTime);

        // The fixture's existing package version is old and unused too.
        string newtonsoft = $@"{Packages}\newtonsoft.json\13.0.3\lib\Newtonsoft.Json.dll";
        File.SetLastWriteTimeUtc(fixture.Folder.PathOf(newtonsoft), fixture.Time.GetUtcNow().AddDays(-5).UtcDateTime);
        File.SetCreationTimeUtc(fixture.Folder.PathOf(newtonsoft), fixture.Time.GetUtcNow().AddDays(-5).UtcDateTime);

        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\App\obj\project.assets.json", "{ \"version\": 3, \"libraries\": { \"Used.Lib/1.0.0\": { \"type\": \"package\" }, \"Lib/1.0.0\": { \"type\": \"project\" } } }");
        fixture.Folder.WriteText($@"{CleaningFixture.SourceFolder}\Orphan\Orphan.csproj", "<Project />");
        fixture.Folder.CreateFile(OrphanBinFile, 8_000);
    }

    #region Public Methods
    [Fact]
    public async Task TheScanOffersEveryPackageVersionAndSuggestsOnlyTheUnusedOldOneAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        using IHost host = fixture.BuildHost([], console);
        CleanScanResult scan = await host.Services.GetRequiredService<ICleaningEngine>().ScanAsync(null, TestContext.Current.CancellationToken);

        List<CleanPlanItem> versions = scan.Plan.Items.Where(item => item.Kind == CleanItemKind.PackageVersion).ToList();
        Assert.Equal(["1.0.0", "13.0.3", "2.0.0", "3.0.0"], versions.Select(item => Path.GetFileName(item.Path)).Order(StringComparer.Ordinal));
        CleanPlanItem suggested = Assert.Single(versions, item => item.IsSuggested);
        Assert.Equal(fixture.Folder.PathOf($@"{Packages}\old.unused\2.0.0"), suggested.Path, StringComparer.OrdinalIgnoreCase);
        CleanPlanItem orphan = Assert.Single(scan.Plan.Items, item => item.Kind == CleanItemKind.UnverifiedBuildOutput);
        Assert.False(orphan.IsSuggested);
        Assert.EndsWith(@"Orphan\bin", orphan.Path, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task QuickCleansOnlyTheSafeItemsAsync()
    {
        HashSet<string> before = fixture.ListFiles();

        CleanRun run = await CleanAsync(CleanSelection.Quick);

        Assert.Equal(CleanOutcome.Completed, run.Outcome);
        Assert.Equal(Expected(before, CleaningFixture.PlannedFiles), fixture.ListFiles());
    }

    [Fact]
    public async Task FullAlsoCleansTheSuggestedPackageVersionButNothingUnconfirmedAsync()
    {
        HashSet<string> before = fixture.ListFiles();

        CleanRun run = await CleanAsync(CleanSelection.Full);

        Assert.Equal(CleanOutcome.Completed, run.Outcome);
        Assert.Empty(run.Skipped);
        Assert.Equal(Expected(before, [.. CleaningFixture.PlannedFiles, OldUnusedFile]), fixture.ListFiles());
        Assert.False(Directory.Exists(fixture.Folder.PathOf($@"{Packages}\old.unused\2.0.0")));
        Assert.True(File.Exists(fixture.Folder.PathOf(OrphanBinFile)));
    }

    [Fact]
    public async Task CustomCleansExactlyTheTickedItemsAsync()
    {
        HashSet<string> before = fixture.ListFiles();
        string[] ticked =
        [
            fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Orphan\bin"),
            fixture.Folder.PathOf($@"{Packages}\fresh.unused\3.0.0"),
            fixture.Folder.PathOf($@"{CleaningFixture.TempFolder}\download.tmp")
        ];

        CleanRun run = await CleanAsync(CleanSelection.Custom(ticked));

        Assert.Equal(CleanOutcome.Completed, run.Outcome);
        Assert.Empty(run.Skipped);
        Assert.Equal(Expected(before, [OrphanBinFile, FreshUnusedFile, $@"{CleaningFixture.TempFolder}\download.tmp"]), fixture.ListFiles());
    }

    [Fact]
    public async Task TickingAPathTheScanDidNotOfferDeletesNothingAsync()
    {
        HashSet<string> before = fixture.ListFiles();
        string[] ticked =
        [
            fixture.Folder.PathOf(Packages),
            fixture.Folder.PathOf(@"Windows\Installer"),
            fixture.Folder.PathOf(@"Windows\Installer\1a2b3c.msi"),
            fixture.Folder.PathOf(@"pagefile.sys"),
            fixture.Folder.PathOf(@"Users\alice\.android\avd\pixel.avd")
        ];

        CleanRun run = await CleanAsync(CleanSelection.Custom(ticked));

        Assert.Equal(CleanOutcome.Completed, run.Outcome);
        Assert.Empty(run.Deleted);
        Assert.Equal(before, fixture.ListFiles());
    }

    [Fact]
    public async Task APlanFileCanNeverBringInReviewItemsAsync()
    {
        HashSet<string> before = fixture.ListFiles();
        using StringAgentConsole console = new StringAgentConsole();
        using IHost host = fixture.BuildHost([], console);
        CleanScanResult scan = await host.Services.GetRequiredService<ICleaningEngine>().ScanAsync(null, TestContext.Current.CancellationToken);
        List<CleanPlanItem> review = scan.Plan.Items.Where(item => item.Kind is CleanItemKind.PackageVersion or CleanItemKind.UnverifiedBuildOutput).ToList();
        CleanPlan reviewOnly = new CleanPlan { Id = scan.Plan.Id, CreatedAt = scan.Plan.CreatedAt, BuildRoots = scan.Plan.BuildRoots, Items = review };

        CleanRun run = await host.Services.GetRequiredService<ICleanExecutor>().ApplyAsync(reviewOnly, [], false, TestContext.Current.CancellationToken);

        Assert.Empty(run.Deleted);
        Assert.Equal(review.Count, run.Skipped.Count);
        Assert.All(run.Skipped, skip => Assert.Equal(CleanSkipReason.NotAllowed, skip.Reason));
        Assert.Equal(before, fixture.ListFiles());
    }

    [Fact]
    public async Task UnconfirmedBuildOutputThatGitTracksIsNeverOfferedAsync()
    {
        string repository = fixture.Folder.PathOf($@"{CleaningFixture.SourceFolder}\Orphan");
        GitCommandLine.Run(repository, "init", "-q");
        GitCommandLine.Run(repository, "add", "-f", "bin/Debug/Orphan.dll");
        using StringAgentConsole console = new StringAgentConsole();
        using IHost host = fixture.BuildHost([], console);

        CleanScanResult scan = await host.Services.GetRequiredService<ICleaningEngine>().ScanAsync(null, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(scan.Plan.Items, item => item.Kind == CleanItemKind.UnverifiedBuildOutput);
    }
    #endregion

    #region Private Methods
    private async Task<CleanRun> CleanAsync(CleanSelection selection)
    {
        using StringAgentConsole console = new StringAgentConsole();
        using IHost host = fixture.BuildHost([], console);
        ICleaningEngine engine = host.Services.GetRequiredService<ICleaningEngine>();
        CleanScanResult scan = await engine.ScanAsync(null, TestContext.Current.CancellationToken);
        return await engine.CleanAsync(scan, null, selection, TestContext.Current.CancellationToken);
    }

    private HashSet<string> Expected(HashSet<string> before, IEnumerable<string> deleted)
    {
        return before.Except(deleted.Select(fixture.Folder.PathOf), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion
}
