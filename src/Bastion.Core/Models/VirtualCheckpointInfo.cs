namespace Bastion.Core.Models;

/// <summary>
/// One checkpoint a hypervisor reported for a virtual machine.
/// </summary>
public sealed class VirtualCheckpointInfo
{
    #region Properties
    public required string MachineName { get; init; }

    public required string Name { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// The folders of the machine's virtual disks, which tell two machines' checkpoints apart
    /// when they were made at the same moment.
    /// </summary>
    public IReadOnlyList<string> DiskFolders { get; init; } = [];
    #endregion
}
