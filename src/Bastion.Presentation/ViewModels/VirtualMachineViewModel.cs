using Bastion.Presentation.Models;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One virtual machine in Clean's review: its name and hypervisor, the size of its disk and
/// checkpoints, and each Hyper-V checkpoint. Bastion never deletes any of it.
/// </summary>
public sealed class VirtualMachineViewModel
{
    #region Properties
    public string Title { get; }

    public string Summary { get; }

    public long SizeOnDisk { get; }

    public IReadOnlyList<CheckpointRow> Checkpoints { get; }

    public bool HasCheckpoints
    {
        get
        {
            return Checkpoints.Count > 0;
        }
    }
    #endregion

    public VirtualMachineViewModel(string title, string summary, long sizeOnDisk, IReadOnlyList<CheckpointRow> checkpoints)
    {
        Title = title;
        Summary = summary;
        SizeOnDisk = sizeOnDisk;
        Checkpoints = checkpoints;
    }
}
