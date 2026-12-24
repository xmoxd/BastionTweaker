using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

public sealed class FixedHardwareInventory : IHardwareInventory
{
    #region Fields
    private readonly List<HardwareDevice> devices;
    #endregion

    public FixedHardwareInventory(params HardwareDevice[] devices)
    {
        this.devices = devices.ToList();
    }

    #region Public Methods
    public IReadOnlyList<HardwareDevice> GetDevices()
    {
        return devices;
    }
    #endregion
}
