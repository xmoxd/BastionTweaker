namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Which hypervisor a virtual machine file belongs to and whether it is a disk or a
/// checkpoint.
/// </summary>
public readonly record struct VirtualMachineFileKind(string Hypervisor, string Kind);
