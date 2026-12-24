namespace Bastion.Core.Interfaces;

/// <summary>
/// The processor's performance and efficiency cores. Without efficiency cores the list is
/// empty and keeping programs on them is not available.
/// </summary>
public interface ICpuTopology
{
    public IReadOnlyList<uint> EfficiencyCpuSets { get; }

    public int PerformanceCoreCount { get; }

    public int EfficiencyCoreCount { get; }
}
