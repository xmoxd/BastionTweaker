using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Finds where Hyper-V and VMware keep virtual machine files on this machine.
/// </summary>
public interface IVirtualMachineInventory
{
    public Task<VirtualMachineInventory> GetInventoryAsync(StorageLocations locations, CancellationToken cancellationToken);
}
