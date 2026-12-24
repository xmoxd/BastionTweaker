using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The hardware in this PC, as far as recommendations need it.
/// </summary>
public interface IHardwareInventory
{
    public IReadOnlyList<HardwareDevice> GetDevices();
}
