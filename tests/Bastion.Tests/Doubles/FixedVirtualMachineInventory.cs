using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Reports virtual machine folders chosen by a test instead of asking Hyper-V and VMware.
/// </summary>
public sealed class FixedVirtualMachineInventory : IVirtualMachineInventory
{
    #region Fields
    private readonly VirtualMachineInventory inventory;
    #endregion

    public FixedVirtualMachineInventory(VirtualMachineInventory inventory)
    {
        this.inventory = inventory;
    }

    #region Public Methods
    public Task<VirtualMachineInventory> GetInventoryAsync(StorageLocations locations, CancellationToken cancellationToken)
    {
        return Task.FromResult(inventory);
    }
    #endregion
}
