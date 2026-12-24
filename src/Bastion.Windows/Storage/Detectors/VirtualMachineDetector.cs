using System.Text.RegularExpressions;
using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports Hyper-V and VMware virtual disks and checkpoints. It searches the folders the
/// inventory names and adds the disks a hypervisor reported directly. Disks can be moved
/// with the hypervisor's tools. Checkpoints carry no action at all: they must be deleted in
/// the hypervisor so their changes merge, and Bastion never deletes one. A Hyper-V
/// checkpoint file is labelled with its machine and checkpoint when Hyper-V reports them.
/// </summary>
public sealed partial class VirtualMachineDetector : IStorageDetector
{
    #region Constants
    private const string HyperV = "Hyper-V";
    private const string VMware = "VMware";
    private const string DiskKind = "disk";
    private const string CheckpointKind = "checkpoint";
    #endregion

    #region Fields
    private readonly IVirtualMachineInventory inventory;
    private readonly IDiskMap diskMap;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.VirtualMachine;
        }
    }
    #endregion

    public VirtualMachineDetector(IVirtualMachineInventory inventory, IDiskMap diskMap)
    {
        this.inventory = inventory;
        this.diskMap = diskMap;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        VirtualMachineInventory found = await inventory.GetInventoryAsync(locations, cancellationToken);
        Dictionary<string, DiskMapFile> files = new Dictionary<string, DiskMapFile>(StringComparer.OrdinalIgnoreCase);
        DiskMapOptions searchOptions = new DiskMapOptions { FileFilter = fileName => Classify(fileName) != null };

        foreach (string root in RemoveNestedRoots(found.SearchRoots))
        {
            if (!Directory.Exists(root))
                continue;

            DiskMapResult search = await diskMap.MapAsync(root, searchOptions, null, cancellationToken);

            foreach (DiskMapFile file in search.MatchedFiles)
            {
                files.TryAdd(file.Path, file);
            }
        }

        foreach (string diskPath in found.KnownDiskPaths)
        {
            DiskMapFile? file = diskMap.GetFile(diskPath);

            if (file != null && Classify(Path.GetFileName(file.Path)) != null)
                files.TryAdd(file.Path, file);
        }

        List<StorageFinding> findings = files.Values.Select(file => CreateFinding(file, found)).ToList();
        return new StorageDetectorResult { Findings = findings, Issues = found.Issues };
    }
    #endregion

    #region Private Methods
    private StorageFinding CreateFinding(DiskMapFile file, VirtualMachineInventory inventory)
    {
        VirtualMachineFileKind kind = Classify(Path.GetFileName(file.Path))!.Value;
        bool isCheckpoint = kind.Kind == CheckpointKind;
        StorageFacts facts = new StorageFacts().Add("hypervisor", kind.Hypervisor).Add("kind", kind.Kind);
        VirtualCheckpointInfo? checkpoint = isCheckpoint && kind.Hypervisor == HyperV ? CheckpointMatcher.Match(file.Path, file.CreationTime, inventory.Checkpoints) : null;
        if (checkpoint != null)
            facts.Add("machine", checkpoint.MachineName).Add("checkpoint", checkpoint.Name).Add("checkpointCreated", (DateTimeOffset?)checkpoint.CreatedAt);
        else
            facts.Add("machine", FindMachine(file.Path, kind.Hypervisor, inventory.DiskMachines));

        return new StorageFinding
        {
            Category = Category,
            Path = file.Path,
            SizeOnDisk = file.AllocatedSize,
            LogicalSize = file.LogicalSize,
            Safety = StorageSafety.Review,
            ExplanationKey = isCheckpoint ? StorageExplanationKeys.VirtualCheckpoint : StorageExplanationKeys.VirtualDisk,
            Action = isCheckpoint ? StorageAction.None : StorageAction.Move,
            LastUsed = file.LastWriteTime,
            Facts = facts.Build()
        };
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Tells disks from checkpoints by file name. Hyper-V checkpoints are .avhd and .avhdx
    /// differencing disks; VMware snapshots are delta disks named name-000001.vmdk, their
    /// state files (.vmsn) and their memory files (name-Snapshot1.vmem).
    /// </summary>
    public static VirtualMachineFileKind? Classify(string fileName)
    {
        string extension = Path.GetExtension(fileName);

        if (string.Equals(extension, ".vhd", StringComparison.OrdinalIgnoreCase) || string.Equals(extension, ".vhdx", StringComparison.OrdinalIgnoreCase))
            return new VirtualMachineFileKind(HyperV, DiskKind);

        if (string.Equals(extension, ".avhd", StringComparison.OrdinalIgnoreCase) || string.Equals(extension, ".avhdx", StringComparison.OrdinalIgnoreCase))
            return new VirtualMachineFileKind(HyperV, CheckpointKind);

        if (string.Equals(extension, ".vmdk", StringComparison.OrdinalIgnoreCase))
            return new VirtualMachineFileKind(VMware, VMwareDeltaDiskPattern().IsMatch(fileName) ? CheckpointKind : DiskKind);

        if (string.Equals(extension, ".vmsn", StringComparison.OrdinalIgnoreCase))
            return new VirtualMachineFileKind(VMware, CheckpointKind);

        if (string.Equals(extension, ".vmem", StringComparison.OrdinalIgnoreCase) && fileName.Contains("Snapshot", StringComparison.OrdinalIgnoreCase))
            return new VirtualMachineFileKind(VMware, CheckpointKind);

        return null;
    }

    /// <summary>
    /// The machine a disk belongs to: the one Hyper-V attached it to, or the one whose disk
    /// shares its folder, as a checkpoint's parent disk does. A VMware machine keeps all its
    /// files in a folder named after it. Null when nothing says.
    /// </summary>
    public static string? FindMachine(string path, string hypervisor, IReadOnlyDictionary<string, string> diskMachines)
    {
        if (diskMachines.TryGetValue(path, out string? attached))
            return attached;

        string? folder = Path.GetDirectoryName(path);

        if (folder == null)
            return null;

        if (string.Equals(hypervisor, VMware, StringComparison.Ordinal))
            return Path.GetFileName(folder);

        List<string> sharing = diskMachines.Where(disk => string.Equals(Path.GetDirectoryName(disk.Key), folder, StringComparison.OrdinalIgnoreCase)).Select(disk => disk.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return sharing.Count == 1 ? sharing[0] : null;
    }

    private static List<string> RemoveNestedRoots(IEnumerable<string> roots)
    {
        List<string> distinct = StoragePath.DistinctPaths(roots);
        return distinct.Where(root => !distinct.Any(other => !string.Equals(other, root, StringComparison.OrdinalIgnoreCase) && StoragePath.IsSameOrInside(root, other))).ToList();
    }

    [GeneratedRegex(@"-\d{6}(-s\d{3})?\.vmdk$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VMwareDeltaDiskPattern();
    #endregion
}
