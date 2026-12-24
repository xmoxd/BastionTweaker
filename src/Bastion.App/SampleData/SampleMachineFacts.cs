using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The Home page's facts for the fictional PC: two drives, a process count and the
/// hardware recommendations are matched against.
/// </summary>
public sealed class SampleMachineFacts : IDriveSummaryProvider, IProcessCounter, IHardwareInventory
{
    #region Constants
    private const long Gigabyte = 1L << 30;
    private const int ProcessCount = 186;
    #endregion

    #region Public Methods
    public IReadOnlyList<DriveSummary> GetDrives()
    {
        return
        [
            new DriveSummary { RootPath = @"C:\", Label = "Windows", TotalSize = 953 * Gigabyte, FreeSpace = 214 * Gigabyte },
            new DriveSummary { RootPath = @"D:\", Label = "Projects", TotalSize = 1863 * Gigabyte, FreeSpace = 1188 * Gigabyte }
        ];
    }

    public int CountProcesses()
    {
        return ProcessCount;
    }

    public IReadOnlyList<HardwareDevice> GetDevices()
    {
        return
        [
            new HardwareDevice(HardwareKind.Board, "Contoso Z790 Creator"),
            new HardwareDevice(HardwareKind.Disk, "Fabrikam NVMe 1TB"),
            new HardwareDevice(HardwareKind.Disk, "Fabrikam NVMe 2TB")
        ];
    }
    #endregion
}
