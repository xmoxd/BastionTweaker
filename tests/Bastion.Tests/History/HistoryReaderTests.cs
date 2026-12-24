using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Services;
using Bastion.Windows.Startup;
using Bastion.Windows.Tweaks;
using Bastion.Windows.Unlock;

namespace Bastion.Tests.History;

/// <summary>
/// History merges the four journals newest first, lists only cleans that deleted
/// something, hides undo records behind the change they revert, and offers Undo only
/// while nothing has changed the same thing since.
/// </summary>
public sealed class HistoryReaderTests : IDisposable
{
    #region Constants
    internal const string CleanedId = "c1ea0000000000000000000000000001";
    private const string PlannedId = "c1ea0000000000000000000000000002";
    private const string RefusedId = "c1ea0000000000000000000000000003";
    #endregion

    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly CleanJournal cleans;
    private readonly StartupJournal startup;
    private readonly ServiceJournal services;
    private readonly AppJournal apps;
    private readonly TweakJournal tweaks;
    private readonly UnlockJournal unlock;
    private readonly HistoryReader reader;
    #endregion

    public HistoryReaderTests()
    {
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.Root);
        cleans = new CleanJournal(appData, TestResets.SetAside());
        startup = new StartupJournal(appData, TestResets.SetAside());
        services = new ServiceJournal(appData, TestResets.SetAside());
        apps = new AppJournal(appData, TestResets.SetAside());
        tweaks = new TweakJournal(appData, TestResets.SetAside());
        unlock = new UnlockJournal(appData, TestResets.SetAside());
        reader = new HistoryReader(cleans, startup, services, apps, tweaks, unlock);
    }

    #region Public Methods
    [Fact]
    public void TheJournalsAreMergedNewestFirstWithoutPlansOrRefusals()
    {
        cleans.Write(Clean(PlannedId, CleanMode.Plan, CleanOutcome.Planned, now.AddHours(-5)));
        cleans.Write(Clean(RefusedId, CleanMode.Apply, CleanOutcome.Refused, now.AddHours(-4)));
        cleans.Write(Clean(CleanedId, CleanMode.Apply, CleanOutcome.Completed, now.AddHours(-3)));
        startup.Write(StartupChangeOf("steam-off", "Steam", false, now.AddHours(-2)));
        services.Write(ServiceChangeOf("sync-manual", ServiceChangeKind.StartType, now.AddHours(-1)));
        apps.Write(new AppChange { Id = "studio", AppId = "Desktop:Machine64:Studio", Name = "Contoso Studio", RemovedAt = now.AddDays(-2) });

        IReadOnlyList<HistoryEntry> entries = reader.ReadAll();

        Assert.Equal(["sync-manual", "steam-off", CleanedId, "studio"], entries.Select(entry => entry.Id));
        Assert.Equal([HistoryCategory.Service, HistoryCategory.Startup, HistoryCategory.Clean, HistoryCategory.App], entries.Select(entry => entry.Category));
        Assert.Equal([HistoryState.CanUndo, HistoryState.CanUndo, HistoryState.CantBeUndone, HistoryState.CantBeUndone], entries.Select(entry => entry.State));
        Assert.Equal(3, entries[2].Clean!.DeletedFileCount);
    }

    [Fact]
    public void AnUndoneChangeShowsAsUndoneAndItsUndoIsNotListed()
    {
        services.Write(ServiceChangeOf("sync-manual", ServiceChangeKind.StartType, now.AddHours(-2)));
        services.Write(ServiceChangeOf("sync-back", ServiceChangeKind.StartType, now.AddHours(-1)));
        ServiceChange undo = new ServiceChange { Id = "sync-undo", ServiceName = "ContosoSync", DisplayName = "Contoso Sync", Kind = ServiceChangeKind.StartType, ChangedAt = now, RevertsChangeId = "sync-back" };
        services.Write(undo);

        IReadOnlyList<HistoryEntry> entries = reader.ReadAll();

        Assert.Equal([("sync-back", HistoryState.Undone), ("sync-manual", HistoryState.ChangedLater)], entries.Select(entry => (entry.Id, entry.State)));
    }

    [Fact]
    public void AStartTypeChangeAndAStopOfTheSameServiceCanBothBeUndone()
    {
        services.Write(ServiceChangeOf("sync-manual", ServiceChangeKind.StartType, now.AddHours(-2)));
        services.Write(ServiceChangeOf("sync-stop", ServiceChangeKind.Stop, now.AddHours(-1)));
        startup.Write(StartupChangeOf("steam-off", "Steam", false, now.AddHours(-4)));
        startup.Write(StartupChangeOf("steam-on", "Steam", true, now.AddHours(-3)));

        IReadOnlyList<HistoryEntry> entries = reader.ReadAll();

        Assert.Equal([("sync-stop", HistoryState.CanUndo), ("sync-manual", HistoryState.CanUndo), ("steam-on", HistoryState.CanUndo), ("steam-off", HistoryState.ChangedLater)], entries.Select(entry => (entry.Id, entry.State)));
    }

    [Fact]
    public void TweakChangesCanBeUndoneWhileLatestAndUnlockActionsNever()
    {
        tweaks.Write(new TweakChange { Id = "ext-on", TweakId = "explorer.file-extensions", TurnedOn = true, ChangedAt = now.AddHours(-4) });
        tweaks.Write(new TweakChange { Id = "ads-on", TweakId = "privacy.advertising-id", TurnedOn = true, ChangedAt = now.AddHours(-3) });
        tweaks.Write(new TweakChange { Id = "ads-off", TweakId = "privacy.advertising-id", TurnedOn = false, ChangedAt = now.AddHours(-2), RevertsChangeId = "ads-on" });
        unlock.Write(new UnlockChange { Id = "deleted", Kind = UnlockChangeKind.Deleted, Subject = @"C:\Users\alex\Downloads\report.tmp", ChangedAt = now.AddHours(-1) });

        IReadOnlyList<HistoryEntry> entries = reader.ReadAll();

        Assert.Equal([("deleted", HistoryCategory.Unlock, HistoryState.CantBeUndone), ("ads-on", HistoryCategory.Tweak, HistoryState.Undone), ("ext-on", HistoryCategory.Tweak, HistoryState.CanUndo)], entries.Select(entry => (entry.Id, entry.Category, entry.State)));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    internal static CleanRun Clean(string id, CleanMode mode, CleanOutcome outcome, DateTimeOffset finishedAt)
    {
        return new CleanRun
        {
            Id = id,
            Mode = mode,
            Outcome = outcome,
            StartedAt = finishedAt.AddMinutes(-1),
            FinishedAt = finishedAt,
            BytesFreed = outcome == CleanOutcome.Completed ? 5_153_960_755L : 0L,
            Deleted = outcome == CleanOutcome.Completed ? [new CleanDeletion { Path = @"C:\Users\alex\AppData\Local\Temp", Removed = true, FileCount = 3, BytesFreed = 5_153_960_755L }] : []
        };
    }

    internal static StartupChange StartupChangeOf(string id, string name, bool enabled, DateTimeOffset at)
    {
        return new StartupChange { Id = id, EntryId = "RegistryCurrentUser:" + name, EntryName = name, Location = StartupLocation.RegistryCurrentUser, WasEnabled = !enabled, IsEnabled = enabled, ChangedAt = at };
    }

    internal static ServiceChange ServiceChangeOf(string id, ServiceChangeKind kind, DateTimeOffset at)
    {
        return new ServiceChange
        {
            Id = id,
            ServiceName = "ContosoSync",
            DisplayName = "Contoso Sync",
            Kind = kind,
            WasStartType = ServiceStartType.Automatic,
            StartType = ServiceStartType.Manual,
            WasRunning = kind == ServiceChangeKind.Stop,
            IsRunning = kind == ServiceChangeKind.Start,
            ChangedAt = at
        };
    }
    #endregion
}
