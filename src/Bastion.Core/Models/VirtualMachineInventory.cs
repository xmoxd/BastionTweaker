namespace Bastion.Core.Models;

/// <summary>
/// Where virtual machine files may be, gathered from Hyper-V and VMware settings.
/// </summary>
public sealed class VirtualMachineInventory
{
    #region Properties
    /// <summary>
    /// Folders to search for virtual disks and checkpoints.
    /// </summary>
    public IReadOnlyList<string> SearchRoots { get; init; } = [];

    /// <summary>
    /// Disk files a hypervisor reported directly.
    /// </summary>
    public IReadOnlyList<string> KnownDiskPaths { get; init; } = [];

    /// <summary>
    /// English sentences describing what could not be read.
    /// </summary>
    public IReadOnlyList<string> Issues { get; init; } = [];

    /// <summary>
    /// The checkpoints Hyper-V reported, with the machine each belongs to.
    /// </summary>
    public IReadOnlyList<VirtualCheckpointInfo> Checkpoints { get; init; } = [];

    /// <summary>
    /// For each disk Hyper-V reported, the name of the machine it is attached to.
    /// </summary>
    public IReadOnlyDictionary<string, string> DiskMachines { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    #endregion
}
