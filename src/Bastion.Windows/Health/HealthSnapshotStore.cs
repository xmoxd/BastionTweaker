using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Health;

/// <summary>
/// Keeps health snapshots as one JSON file in the "health" folder of Bastion's data folder,
/// which only administrators and SYSTEM can change. The first snapshot is always kept, for the
/// before-and-after comparison; past the limit the oldest of the others go first.
/// </summary>
public sealed class HealthSnapshotStore : IHealthSnapshotStore
{
    #region Constants
    private const string FolderName = "health";
    private const string FileName = "snapshots.json";
    public const int MaximumSnapshots = 500;
    #endregion

    #region Static Fields
    private static readonly object syncLock = new object();
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    #endregion

    public HealthSnapshotStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public IReadOnlyList<HealthSnapshot> ReadAll()
    {
        lock (syncLock)
        {
            return Load();
        }
    }

    public void Save(HealthSnapshot snapshot)
    {
        lock (syncLock)
        {
            List<HealthSnapshot> snapshots = Load();
            int index = snapshots.FindIndex(s => string.Equals(s.Id, snapshot.Id, StringComparison.Ordinal));
            if (index >= 0)
                snapshots[index] = snapshot;
            else
                snapshots.Add(snapshot);

            snapshots = snapshots.OrderBy(s => s.TakenAt).ToList();
            while (snapshots.Count > MaximumSnapshots)
                snapshots.RemoveAt(1);

            DataFiles.Write(GetPath(), WindowsDataFormats.HealthSnapshots, snapshots);
        }
    }
    #endregion

    #region Private Methods
    private List<HealthSnapshot> Load()
    {
        List<HealthSnapshot>? snapshots = DataFiles.Read(GetPath(), WindowsDataFormats.HealthSnapshots, resets);
        return snapshots == null ? [] : snapshots.OrderBy(s => s.TakenAt).ToList();
    }

    private string GetPath()
    {
        return Path.Join(appData.GetFolder(FolderName), FileName);
    }
    #endregion
}
