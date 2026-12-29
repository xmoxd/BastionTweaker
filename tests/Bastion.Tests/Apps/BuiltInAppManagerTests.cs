using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;

namespace Bastion.Tests.Apps;

/// <summary>
/// Reading, removing and restoring built-in Windows apps against a fake package system:
/// only listed apps that are present or were removed are shown, a removal counts only
/// when the app is gone, and an app that is back after removal is reported.
/// </summary>
public sealed class BuiltInAppManagerTests : IDisposable
{
    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FakeBuiltInPackages packages = new FakeBuiltInPackages(Package("Clipchamp.Clipchamp"), Package("Microsoft.BingNews"), Package("Microsoft.WindowsStore"), Package("Microsoft.Windows.Photos"));
    private readonly FixedTimeProvider clock = new FixedTimeProvider(now);
    private readonly AppJournal journal;
    private readonly BuiltInAppManager manager;
    #endregion

    public BuiltInAppManagerTests()
    {
        journal = new AppJournal(new FixedAppDataFolder(folder.Root), TestResets.SetAside());
        manager = new BuiltInAppManager(packages, packages, journal, clock);
    }

    #region Public Methods
    [Fact]
    public void OnlyListedAppsThatArePresentAreRead()
    {
        IReadOnlyList<BuiltInAppState> states = manager.ReadAll();

        Assert.Equal(["Clipchamp.Clipchamp", "Microsoft.BingNews"], states.Select(state => state.Definition.PackageName));
        Assert.All(states, state => Assert.Equal(BuiltInAppStatus.Installed, state.Status));
    }

    [Fact]
    public async Task ARemovedAppIsJournaledAndListedAsRemovedAsync()
    {
        BuiltInRemovalReport report = await manager.RemoveAsync(["Clipchamp.Clipchamp"], false, "before", CancellationToken.None);

        Assert.Equal(BuiltInRemovalResult.Removed, Assert.Single(report.Outcomes).Result);
        Assert.Empty(packages.RestorePoints);
        AppChange change = Assert.Single(journal.ReadAll());
        Assert.Equal(("BuiltIn:Clipchamp.Clipchamp", AppKind.BuiltIn, false, now), (change.AppId, change.Kind, change.IsRestore, change.RemovedAt));
        Assert.Equal(BuiltInAppStatus.Removed, manager.ReadAll().Single(state => state.Definition.PackageName == "Clipchamp.Clipchamp").Status);
    }

    [Fact]
    public async Task ProtectedAndUnlistedPackagesAreNeverRemovedAsync()
    {
        BuiltInRemovalReport report = await manager.RemoveAsync(["Microsoft.WindowsStore", "Microsoft.Windows.Photos", "Contoso.Notes"], false, "before", CancellationToken.None);

        Assert.All(report.Outcomes, outcome => Assert.Equal(BuiltInRemovalResult.Failed, outcome.Result));
        Assert.Empty(packages.Removed);
        Assert.Empty(journal.ReadAll());
    }

    [Fact]
    public async Task RefusalsAndAppsThatStayAreReportedAsync()
    {
        packages.Refusals["Clipchamp.Clipchamp"] = "Access is denied.";
        packages.Stubborn.Add("Microsoft.BingNews");

        BuiltInRemovalReport report = await manager.RemoveAsync(["Clipchamp.Clipchamp", "Microsoft.BingNews"], false, "before", CancellationToken.None);

        Assert.Equal([(BuiltInRemovalResult.Failed, "Access is denied."), (BuiltInRemovalResult.StillPresent, null)], report.Outcomes.Select(outcome => (outcome.Result, outcome.Detail)));
        Assert.Empty(journal.ReadAll());
    }

    [Fact]
    public async Task ARestorePointIsMadeFirstOnlyWhenAskedAsync()
    {
        await manager.RemoveAsync(["Clipchamp.Clipchamp"], true, "before", CancellationToken.None);

        Assert.Equal(["before"], packages.RestorePoints);
    }

    [Fact]
    public async Task NothingIsRemovedWhenTheRestorePointFailsAsync()
    {
        packages.RestorePointRefusal = "System Protection is off.";

        BuiltInRemovalReport report = await manager.RemoveAsync(["Clipchamp.Clipchamp"], true, "before", CancellationToken.None);

        Assert.Equal((true, "System Protection is off."), (report.RestorePointFailed, report.RestorePointDetail));
        Assert.Empty(packages.Removed);
    }

    [Fact]
    public async Task AnAppThatIsBackAfterRemovalIsReportedAsync()
    {
        await manager.RemoveAsync(["Clipchamp.Clipchamp"], false, "before", CancellationToken.None);
        packages.Add(Package("Clipchamp.Clipchamp"));

        BuiltInAppState state = manager.ReadAll().Single(candidate => candidate.Definition.PackageName == "Clipchamp.Clipchamp");

        Assert.Equal(BuiltInAppStatus.CameBack, state.Status);
        Assert.NotNull(state.Package);
    }

    [Fact]
    public async Task RestoreRegistersTheKeptFilesAndIsJournaledAsync()
    {
        await manager.RemoveAsync(["Clipchamp.Clipchamp"], false, "before", CancellationToken.None);
        clock.Advance(TimeSpan.FromDays(1));

        BuiltInRestoreOutcome outcome = await manager.RestoreAsync("Clipchamp.Clipchamp", CancellationToken.None);

        Assert.Equal(BuiltInRestoreResult.Restored, outcome.Result);
        Assert.Equal([@"C:\Program Files\WindowsApps\Clipchamp.Clipchamp_8wekyb3d8bbwe\AppxManifest.xml"], packages.Registered);
        Assert.True(journal.ReadAll().MaxBy(change => change.RemovedAt)!.IsRestore);
        Assert.Equal(BuiltInAppStatus.Installed, manager.ReadAll().Single(state => state.Definition.PackageName == "Clipchamp.Clipchamp").Status);
    }

    [Fact]
    public async Task RestoreGivesTheStorePageWhenTheFilesAreGoneAsync()
    {
        await manager.RemoveAsync(["Clipchamp.Clipchamp"], false, "before", CancellationToken.None);
        packages.DeletedFolders.Add(@"C:\Program Files\WindowsApps\Clipchamp.Clipchamp_8wekyb3d8bbwe");

        BuiltInRestoreOutcome outcome = await manager.RestoreAsync("Clipchamp.Clipchamp", CancellationToken.None);

        Assert.Equal((BuiltInRestoreResult.FilesGone, "ms-windows-store://pdp/?ProductId=9P1J8S7CCWWT"), (outcome.Result, outcome.StoreLink));
        Assert.Empty(packages.Registered);
    }
    #endregion

    #region Static Methods
    internal static BuiltInPackage Package(string name, long sizeBytes = 64L << 20)
    {
        return new BuiltInPackage
        {
            PackageName = name,
            FamilyName = name + "_8wekyb3d8bbwe",
            FullName = name + "_1.0.0.0_x64__8wekyb3d8bbwe",
            Publisher = "Microsoft Corporation",
            Version = "1.0.0.0",
            InstallLocation = @"C:\Program Files\WindowsApps\" + name + "_8wekyb3d8bbwe",
            SizeBytes = sizeBytes,
            IsInstalled = true,
            IsProvisioned = true
        };
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
