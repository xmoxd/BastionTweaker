using Bastion.Windows.Storage.Detectors;

namespace Bastion.Tests.Storage;

/// <summary>
/// Which machine a virtual disk belongs to, so Clean can list disks and checkpoints by
/// machine.
/// </summary>
public sealed class VirtualMachineOwnerTests
{
    #region Static Fields
    private static readonly Dictionary<string, string> attached = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [@"D:\Hyper-V\Lab\Lab_6F1C.avhdx"] = "Lab",
        [@"D:\Hyper-V\Shared\Web.vhdx"] = "Web",
        [@"D:\Hyper-V\Shared\Api.vhdx"] = "Api"
    };
    #endregion

    #region Public Methods
    [Fact]
    public void ADiskHyperVAttachedIsNamedByItsMachine()
    {
        Assert.Equal("Lab", VirtualMachineDetector.FindMachine(@"d:\hyper-v\lab\lab_6f1c.avhdx", "Hyper-V", attached));
    }

    [Fact]
    public void AParentDiskInTheFolderOfOneMachinesDiskBelongsToThatMachine()
    {
        Assert.Equal("Lab", VirtualMachineDetector.FindMachine(@"D:\Hyper-V\Lab\Lab.vhdx", "Hyper-V", attached));
    }

    [Fact]
    public void AFolderSharedByTwoMachinesOrUnknownToHyperVNamesNoMachine()
    {
        Assert.Null(VirtualMachineDetector.FindMachine(@"D:\Hyper-V\Shared\Old.vhdx", "Hyper-V", attached));
        Assert.Null(VirtualMachineDetector.FindMachine(@"E:\Disks\Spare.vhdx", "Hyper-V", attached));
    }

    [Fact]
    public void AVMwareMachineIsNamedByItsFolder()
    {
        Assert.Equal("Northwind Dev", VirtualMachineDetector.FindMachine(@"C:\Users\alex\Documents\Virtual Machines\Northwind Dev\Northwind Dev-000001.vmdk", "VMware", attached));
    }
    #endregion
}
