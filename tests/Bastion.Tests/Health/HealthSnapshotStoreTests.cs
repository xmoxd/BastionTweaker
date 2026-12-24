using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Windows.Health;

namespace Bastion.Tests.Health;

public sealed class HealthSnapshotStoreTests : IDisposable
{
    #region Fields
    private readonly string root = Path.Join(Path.GetTempPath(), "bastion-health-" + Guid.NewGuid().ToString("N"));
    #endregion

    #region Public Methods
    [Fact]
    public void SnapshotsAreKeptOldestFirstAndSavingOneAgainReplacesIt()
    {
        HealthSnapshotStore store = new HealthSnapshotStore(new FixedAppDataFolder(root), TestResets.SetAside());
        DateTimeOffset start = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        HealthSnapshot later = new HealthSnapshot { Id = "b", TakenAt = start.AddDays(1), Trigger = HealthTrigger.Clean, ProcessCount = 150 };
        store.Save(later);
        store.Save(new HealthSnapshot { Id = "a", TakenAt = start, Trigger = HealthTrigger.FirstRun, ProcessCount = 200 });
        later.IdleMemoryBytes = 123;
        store.Save(later);

        IReadOnlyList<HealthSnapshot> snapshots = new HealthSnapshotStore(new FixedAppDataFolder(root), TestResets.SetAside()).ReadAll();

        Assert.Equal(["a", "b"], snapshots.Select(s => s.Id));
        Assert.Equal(HealthTrigger.FirstRun, snapshots[0].Trigger);
        Assert.Equal(123, snapshots[1].IdleMemoryBytes);
    }

    [Fact]
    public void PastTheLimitTheFirstSnapshotStaysAndTheNextOldestGo()
    {
        HealthSnapshotStore store = new HealthSnapshotStore(new FixedAppDataFolder(root), TestResets.SetAside());
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        for (int i = 0; i < HealthSnapshotStore.MaximumSnapshots + 3; i++)
            store.Save(new HealthSnapshot { Id = "s" + i, TakenAt = start.AddHours(i), Trigger = HealthTrigger.Clean });

        IReadOnlyList<HealthSnapshot> snapshots = store.ReadAll();

        Assert.Equal(HealthSnapshotStore.MaximumSnapshots, snapshots.Count);
        Assert.Equal("s0", snapshots[0].Id);
        Assert.Equal("s4", snapshots[1].Id);
    }

    [Fact]
    public void ADamagedFileReadsAsNoSnapshots()
    {
        FixedAppDataFolder folder = new FixedAppDataFolder(root);
        File.WriteAllText(Path.Join(folder.GetFolder("health"), "snapshots.json"), "{ not json");

        Assert.Empty(new HealthSnapshotStore(folder, TestResets.SetAside()).ReadAll());
    }

    [Fact]
    public void TheBootTimeIsReadFromTheDiagnosticsEvent()
    {
        string xml = "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><EventData><Data Name='BootTsVersion'>2</Data><Data Name='BootTime'>41234</Data></EventData></Event>";

        Assert.Equal(41234, BootPerformanceSource.ParseBootTime(xml));
        Assert.Null(BootPerformanceSource.ParseBootTime("<Event><EventData /></Event>"));
        Assert.Null(BootPerformanceSource.ParseBootTime("not xml"));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }
    #endregion
}
