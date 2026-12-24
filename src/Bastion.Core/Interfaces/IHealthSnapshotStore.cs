using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps health snapshots in Bastion's protected data folder, oldest first.
/// </summary>
public interface IHealthSnapshotStore
{
    public IReadOnlyList<HealthSnapshot> ReadAll();

    /// <summary>
    /// Adds the snapshot, or replaces the one with the same id.
    /// </summary>
    public void Save(HealthSnapshot snapshot);
}
