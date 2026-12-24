using System.Management;
using System.Text.RegularExpressions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Gathers where virtual machine files are. For Hyper-V: the default folders from the
/// registry and, when the Hyper-V WMI provider answers, every attached disk. For VMware:
/// each profile's default VM folder and the folders of the VMs in its inventory.
/// </summary>
public sealed partial class HypervisorInventory : IVirtualMachineInventory
{
    #region Constants
    private const string HyperVNamespace = @"root\virtualization\v2";
    private const string HyperVDiskQuery = "SELECT InstanceID, HostResource FROM Msvm_StorageAllocationSettingData WHERE ResourceType = 31";
    private const string HyperVMachineQuery = "SELECT Name, ElementName FROM Msvm_ComputerSystem WHERE Caption = 'Virtual Machine'";
    private const string HyperVCheckpointQuery = "SELECT ElementName, CreationTime, VirtualSystemIdentifier FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType LIKE 'Microsoft:Hyper-V:Snapshot:%'";
    private const string InstancePrefix = "Microsoft:";
    private const string HyperVKeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Virtualization";
    private const string VMwareSettingsFolder = @"AppData\Roaming\VMware";
    private const string VMwarePreferencesFile = "preferences.ini";
    private const string VMwareInventoryFile = "inventory.vmls";
    private const string VMwareDefaultFolder = @"Documents\Virtual Machines";
    private const string VMwareDefaultPathKey = "prefvmx.defaultVMPath";
    private const string VMwareConfigSuffix = ".config";
    #endregion

    #region Public Methods
    public Task<VirtualMachineInventory> GetInventoryAsync(StorageLocations locations, CancellationToken cancellationToken)
    {
        return Task.Run(() => GetInventory(locations), cancellationToken);
    }
    #endregion

    #region Private Methods
    private static VirtualMachineInventory GetInventory(StorageLocations locations)
    {
        List<string> roots = [];
        List<string> knownDisks = [];
        List<string> issues = [];
        Dictionary<string, List<string>> diskFolders = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        roots.Add(Path.Join(locations.ProgramData, @"Microsoft\Windows\Virtual Hard Disks"));
        roots.Add(Path.Join(locations.SystemDrive, @"Users\Public\Documents\Hyper-V\Virtual hard disks"));
        AddIfPresent(roots, RegistryValues.ReadString(RegistryHive.LocalMachine, RegistryView.Registry64, HyperVKeyPath, "DefaultVirtualHardDiskPath"));
        AddIfPresent(roots, RegistryValues.ReadString(RegistryHive.LocalMachine, RegistryView.Registry64, HyperVKeyPath, "DefaultExternalDataRoot"));
        Dictionary<string, string> diskMachineIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        AddHyperVDisks(roots, knownDisks, diskFolders, diskMachineIds, issues);
        Dictionary<string, string> machineNames = ReadHyperVMachineNames();
        List<VirtualCheckpointInfo> checkpoints = ReadHyperVCheckpoints(diskFolders, machineNames);
        Dictionary<string, string> diskMachines = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, string> disk in diskMachineIds)
            diskMachines[disk.Key] = machineNames.TryGetValue(disk.Value, out string? name) ? name : disk.Value;

        foreach (UserProfileLocation profile in locations.UserProfiles)
        {
            AddVMwareFolders(profile, roots);
        }

        return new VirtualMachineInventory { SearchRoots = roots, KnownDiskPaths = knownDisks, Issues = issues, Checkpoints = checkpoints, DiskMachines = diskMachines };
    }

    private static void AddHyperVDisks(List<string> roots, List<string> knownDisks, Dictionary<string, List<string>> diskFolders, Dictionary<string, string> diskMachineIds, List<string> issues)
    {
        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher(HyperVNamespace, HyperVDiskQuery);
            using ManagementObjectCollection results = searcher.Get();

            foreach (ManagementBaseObject result in results)
            {
                using (result)
                {
                    if (result["HostResource"] is not string[] hostResources)
                        continue;

                    string? machineId = MachineIdOf(result["InstanceID"] as string);

                    foreach (string diskPath in hostResources.Where(Path.IsPathFullyQualified))
                    {
                        knownDisks.Add(diskPath);
                        AddIfPresent(roots, Path.GetDirectoryName(diskPath));

                        if (machineId == null)
                            continue;

                        diskMachineIds[diskPath] = machineId;
                        if (!diskFolders.TryGetValue(machineId, out List<string>? folders))
                        {
                            folders = [];
                            diskFolders[machineId] = folders;
                        }

                        AddIfPresent(folders, Path.GetDirectoryName(diskPath));
                    }
                }
            }
        }
        catch (ManagementException exception) when (exception.ErrorCode == ManagementStatus.InvalidNamespace || exception.ErrorCode == ManagementStatus.InvalidClass)
        {
            // Hyper-V is not installed; there is nothing more to find.
        }
        catch (ManagementException exception) when (exception.ErrorCode == ManagementStatus.AccessDenied)
        {
            issues.Add("Listing Hyper-V disks needs administrator rights; only the default Hyper-V folders and the folders of known disks were searched.");
        }
        catch (UnauthorizedAccessException)
        {
            issues.Add("Listing Hyper-V disks needs administrator rights; only the default Hyper-V folders and the folders of known disks were searched.");
        }
    }

    /// <summary>
    /// The name of each Hyper-V machine by its id. Without Hyper-V or the rights to ask, none.
    /// </summary>
    private static Dictionary<string, string> ReadHyperVMachineNames()
    {
        Dictionary<string, string> machineNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using ManagementObjectSearcher machines = new ManagementObjectSearcher(HyperVNamespace, HyperVMachineQuery);
            using ManagementObjectCollection results = machines.Get();

            foreach (ManagementBaseObject result in results)
            {
                using (result)
                {
                    if (result["Name"] is string id && result["ElementName"] is string name)
                        machineNames[id] = name;
                }
            }
        }
        catch (ManagementException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return machineNames;
    }

    /// <summary>
    /// Lists Hyper-V checkpoints with their machine's name. It only reads; Bastion never
    /// deletes or changes a checkpoint. Without Hyper-V or the rights to ask, there are none.
    /// </summary>
    private static List<VirtualCheckpointInfo> ReadHyperVCheckpoints(Dictionary<string, List<string>> diskFolders, Dictionary<string, string> machineNames)
    {
        List<VirtualCheckpointInfo> checkpoints = [];

        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher(HyperVNamespace, HyperVCheckpointQuery);
            using ManagementObjectCollection snapshots = searcher.Get();

            foreach (ManagementBaseObject snapshot in snapshots)
            {
                using (snapshot)
                {
                    if (snapshot["VirtualSystemIdentifier"] is not string machineId || snapshot["CreationTime"] is not string created)
                        continue;

                    string machineName = machineNames.TryGetValue(machineId, out string? found) ? found : machineId;
                    DateTimeOffset createdAt = new DateTimeOffset(ManagementDateTimeConverter.ToDateTime(created).ToUniversalTime(), TimeSpan.Zero);
                    IReadOnlyList<string> folders = diskFolders.TryGetValue(machineId, out List<string>? list) ? list : [];
                    checkpoints.Add(new VirtualCheckpointInfo { MachineName = machineName, Name = snapshot["ElementName"] as string ?? string.Empty, CreatedAt = createdAt, DiskFolders = folders });
                }
            }
        }
        catch (ManagementException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (ArgumentOutOfRangeException)
        {
            return [];
        }

        return checkpoints;
    }

    private static void AddVMwareFolders(UserProfileLocation profile, List<string> roots)
    {
        string settingsFolder = Path.Join(profile.ProfilePath, VMwareSettingsFolder);
        roots.Add(Path.Join(profile.ProfilePath, VMwareDefaultFolder));

        foreach (KeyValuePair<string, string> setting in ReadVMwareSettings(Path.Join(settingsFolder, VMwarePreferencesFile)))
        {
            if (string.Equals(setting.Key, VMwareDefaultPathKey, StringComparison.OrdinalIgnoreCase))
                AddIfPresent(roots, setting.Value);
        }

        foreach (KeyValuePair<string, string> setting in ReadVMwareSettings(Path.Join(settingsFolder, VMwareInventoryFile)))
        {
            if (setting.Key.EndsWith(VMwareConfigSuffix, StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(setting.Value))
                AddIfPresent(roots, Path.GetDirectoryName(setting.Value));
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads the machine's id from a resource's instance id, "Microsoft:&lt;machine id&gt;\...".
    /// </summary>
    private static string? MachineIdOf(string? instanceId)
    {
        if (instanceId == null || !instanceId.StartsWith(InstancePrefix, StringComparison.OrdinalIgnoreCase))
            return null;
        int end = instanceId.IndexOf('\\', InstancePrefix.Length);
        if (end <= InstancePrefix.Length)
            return null;
        return instanceId.Substring(InstancePrefix.Length, end - InstancePrefix.Length);
    }

    private static void AddIfPresent(List<string> roots, string? folder)
    {
        if (!string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder))
            roots.Add(folder);
    }

    /// <summary>
    /// Reads VMware settings lines of the form key = "value".
    /// </summary>
    private static IEnumerable<KeyValuePair<string, string>> ReadVMwareSettings(string filePath)
    {
        foreach (string line in FolderListing.ReadLines(filePath))
        {
            Match match = VMwareSettingPattern().Match(line);

            if (match.Success)
                yield return new KeyValuePair<string, string>(match.Groups["key"].Value, match.Groups["value"].Value);
        }
    }

    [GeneratedRegex(@"^\s*(?<key>[^=\s]+)\s*=\s*""(?<value>[^""]*)""", RegexOptions.CultureInvariant)]
    private static partial Regex VMwareSettingPattern();
    #endregion
}
