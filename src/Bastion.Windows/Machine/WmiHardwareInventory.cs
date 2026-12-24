using System.Management;
using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Machine;

/// <summary>
/// Reads the hardware from WMI: disk models, the board's and the PC's maker, and every
/// device's name and maker. A query that fails adds nothing, so a recommendation that
/// needs that hardware treats it as absent only when the other queries also miss it.
/// </summary>
public sealed class WmiHardwareInventory : IHardwareInventory
{
    #region Constants
    private const string DiskQuery = "SELECT Model FROM Win32_DiskDrive";
    private const string BoardQuery = "SELECT Manufacturer, Product FROM Win32_BaseBoard";
    private const string SystemQuery = "SELECT Manufacturer, Model FROM Win32_ComputerSystem";
    private const string DeviceQuery = "SELECT Name, Manufacturer FROM Win32_PnPEntity";
    #endregion

    #region Public Methods
    public IReadOnlyList<HardwareDevice> GetDevices()
    {
        List<HardwareDevice> devices = [];
        Add(devices, HardwareKind.Disk, DiskQuery, "Model");
        Add(devices, HardwareKind.Board, BoardQuery, "Manufacturer", "Product");
        Add(devices, HardwareKind.Board, SystemQuery, "Manufacturer", "Model");
        Add(devices, HardwareKind.Device, DeviceQuery, "Name", "Manufacturer");
        return devices.Distinct().ToList();
    }
    #endregion

    #region Static Methods
    private static void Add(List<HardwareDevice> devices, HardwareKind kind, string query, params string[] properties)
    {
        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher(query);
            using ManagementObjectCollection results = searcher.Get();

            foreach (ManagementBaseObject result in results)
            {
                using (result)
                {
                    foreach (string property in properties)
                    {
                        if (result[property] is string value && !string.IsNullOrWhiteSpace(value))
                            devices.Add(new HardwareDevice(kind, value.Trim()));
                    }
                }
            }
        }
        catch (ManagementException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (COMException)
        {
        }
    }
    #endregion
}
