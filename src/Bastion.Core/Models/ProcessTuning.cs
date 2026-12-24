namespace Bastion.Core.Models;

/// <summary>
/// A process's scheduling state: what a session may change and must put back.
/// </summary>
public sealed class ProcessTuning
{
    #region Constants
    public const int IdlePriority = 0x40;
    public const int BelowNormalPriority = 0x4000;
    public const int NormalPriority = 0x20;
    public const int AboveNormalPriority = 0x8000;
    public const int HighPriority = 0x80;
    public const int RealtimePriority = 0x100;
    #endregion

    #region Properties
    /// <summary>
    /// The Windows priority class, such as <see cref="NormalPriority"/>.
    /// </summary>
    public required int PriorityClass { get; init; }

    /// <summary>
    /// The power throttling control mask; zero means Windows decides.
    /// </summary>
    public uint ThrottleControl { get; init; }

    public uint ThrottleState { get; init; }

    /// <summary>
    /// The process's default CPU sets; empty means none, so it may run on any core.
    /// </summary>
    public IReadOnlyList<uint> CpuSets { get; init; } = [];

    /// <summary>
    /// True for a process Windows marks critical; a session never touches one.
    /// </summary>
    public bool IsCritical { get; init; }
    #endregion
}
