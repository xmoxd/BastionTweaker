using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Health;

public sealed class FixedBootTimeSource : IBootTimeSource
{
    #region Properties
    public BootRecord? Latest { get; set; }

    /// <summary>
    /// When Windows last started; a day before the tests' clocks start unless set.
    /// </summary>
    public DateTimeOffset StartedAt { get; set; } = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    #endregion

    #region Public Methods
    public BootRecord? ReadLatest()
    {
        return Latest;
    }

    public DateTimeOffset ReadStartedAt()
    {
        return StartedAt;
    }
    #endregion
}

public sealed class FixedMachineMemory : IMachineMemory
{
    #region Properties
    public long TotalBytes { get; set; }

    public long InUseBytes { get; set; }

    public TimeSpan SinceLastInput { get; set; }
    #endregion
}

public sealed class FixedStartupSource : IStartupSource
{
    #region Properties
    public List<StartupEntry> Entries { get; } = [];

    public bool Fails { get; set; }
    #endregion

    #region Public Methods
    public bool Reads(StartupLocation location)
    {
        return true;
    }

    public IReadOnlyList<StartupEntry> Read()
    {
        if (Fails)
            throw new UnauthorizedAccessException();
        return Entries;
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
    }
    #endregion

    #region Static Methods
    public static StartupEntry Entry(string name, bool enabled)
    {
        return new StartupEntry { Id = name, Name = name, Command = name + ".exe", Location = StartupLocation.RegistryCurrentUser, Key = name, IsEnabled = enabled };
    }
    #endregion
}

public sealed class MemorySnapshotStore : IHealthSnapshotStore
{
    #region Properties
    public List<HealthSnapshot> Snapshots { get; } = [];

    /// <summary>
    /// Saving fails as a full or locked disk would.
    /// </summary>
    public bool Fails { get; set; }
    #endregion

    #region Public Methods
    public IReadOnlyList<HealthSnapshot> ReadAll()
    {
        return Snapshots.OrderBy(s => s.TakenAt).ToList();
    }

    public void Save(HealthSnapshot snapshot)
    {
        if (Fails)
            throw new IOException("The disk is full.");
        Snapshots.RemoveAll(s => s.Id == snapshot.Id);
        Snapshots.Add(snapshot);
    }
    #endregion
}
