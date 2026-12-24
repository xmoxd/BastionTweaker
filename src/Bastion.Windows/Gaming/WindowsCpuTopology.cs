using Bastion.Core.Interfaces;
using Windows.Win32;
using Windows.Win32.System.SystemInformation;

namespace Bastion.Windows.Gaming;

/// <summary>
/// Reads the processor's CPU sets from Windows. On a processor with performance and
/// efficiency cores the efficiency cores have the lowest efficiency class; when every core
/// has the same class there are no efficiency cores to keep programs on.
/// </summary>
public sealed unsafe class WindowsCpuTopology : ICpuTopology
{
    #region Fields
    private readonly Lazy<(List<uint> Efficiency, int Performance, int EfficiencyCount)> sets = new Lazy<(List<uint>, int, int)>(Read);
    #endregion

    #region Properties
    public IReadOnlyList<uint> EfficiencyCpuSets
    {
        get
        {
            return sets.Value.Efficiency;
        }
    }

    public int PerformanceCoreCount
    {
        get
        {
            return sets.Value.Performance;
        }
    }

    public int EfficiencyCoreCount
    {
        get
        {
            return sets.Value.EfficiencyCount;
        }
    }
    #endregion

    #region Static Methods
    private static (List<uint>, int, int) Read()
    {
        uint length = 0;
        PInvoke.GetSystemCpuSetInformation(null, 0, &length, default, 0);
        if (length == 0)
            return ([], Environment.ProcessorCount, 0);

        byte[] buffer = new byte[length];
        List<(uint Id, byte Class, byte Core, ushort Group)> entries = [];
        fixed (byte* start = buffer)
        {
            if (!PInvoke.GetSystemCpuSetInformation((SYSTEM_CPU_SET_INFORMATION*)start, length, &length, default, 0))
                return ([], Environment.ProcessorCount, 0);

            uint offset = 0;
            while (offset < length)
            {
                SYSTEM_CPU_SET_INFORMATION* entry = (SYSTEM_CPU_SET_INFORMATION*)(start + offset);
                if (entry->Size == 0)
                    break;
                if (entry->Type == CPU_SET_INFORMATION_TYPE.CpuSetInformation)
                    entries.Add((entry->Anonymous.CpuSet.Id, entry->Anonymous.CpuSet.EfficiencyClass, entry->Anonymous.CpuSet.CoreIndex, entry->Anonymous.CpuSet.Group));
                offset += entry->Size;
            }
        }

        return Classify(entries);
    }

    /// <summary>
    /// Splits CPU sets into efficiency and performance cores by efficiency class.
    /// </summary>
    public static (List<uint> Efficiency, int Performance, int EfficiencyCount) Classify(IReadOnlyList<(uint Id, byte Class, byte Core, ushort Group)> entries)
    {
        if (entries.Count == 0)
            return ([], Environment.ProcessorCount, 0);

        byte lowest = entries.Min(e => e.Class);
        byte highest = entries.Max(e => e.Class);
        int cores = entries.Select(e => (e.Group, e.Core)).Distinct().Count();
        if (lowest == highest)
            return ([], cores, 0);

        List<(uint Id, byte Class, byte Core, ushort Group)> efficiency = entries.Where(e => e.Class == lowest).ToList();
        int efficiencyCores = efficiency.Select(e => (e.Group, e.Core)).Distinct().Count();
        return (efficiency.Select(e => e.Id).ToList(), cores - efficiencyCores, efficiencyCores);
    }
    #endregion
}
