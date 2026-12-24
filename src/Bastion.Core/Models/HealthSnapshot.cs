using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The PC's measures at one moment. A measure Bastion could not read is null.
/// </summary>
public sealed class HealthSnapshot
{
    #region Properties
    public required string Id { get; init; }

    public required DateTimeOffset TakenAt { get; init; }

    public required HealthTrigger Trigger { get; init; }

    /// <summary>
    /// The change the snapshot follows; empty for the first snapshot and after a restart.
    /// </summary>
    public HealthCause? Cause { get; init; }

    /// <summary>
    /// The duration of the Windows start the snapshot was taken in, from the diagnostics
    /// record; filled in later when Windows had not written the record yet.
    /// </summary>
    public double? StartupSeconds { get; set; }

    public DateTimeOffset? BootRecordedAt { get; set; }

    /// <summary>
    /// When the Windows start the snapshot was taken in began, which tells one start from the
    /// next even before Windows writes its record. Empty in snapshots kept before it existed.
    /// </summary>
    public DateTimeOffset? WindowsStartedAt { get; init; }

    public int? ProcessCount { get; init; }

    /// <summary>
    /// Memory in use after a quiet minute with no input; filled in later when the snapshot
    /// was taken while the PC was busy.
    /// </summary>
    public long? IdleMemoryBytes { get; set; }

    public long? TotalMemoryBytes { get; init; }

    public int? StartupAppsOn { get; init; }

    public string? SystemDrive { get; init; }

    public long? FreeSpaceBytes { get; init; }

    public long? TotalSpaceBytes { get; init; }
    #endregion
}
