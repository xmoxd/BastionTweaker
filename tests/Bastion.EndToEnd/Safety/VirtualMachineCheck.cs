using System.Management;

namespace Bastion.EndToEnd.Safety;

/// <summary>
/// Tells whether this Windows runs inside a virtual machine, from what the firmware
/// reports: the computer's maker and model and the BIOS maker. A physical PC reports its
/// real maker; every common virtual platform reports itself. Hyper-V being turned on is
/// not enough, because a physical host with Hyper-V also sees a hypervisor.
/// </summary>
public static class VirtualMachineCheck
{
    #region Static Fields
    // Maker and model pairs that only virtual platforms report. A model of null accepts
    // any model from that maker.
    private static readonly (string Maker, string? Model)[] virtualPlatforms =
    [
        ("Microsoft Corporation", "Virtual Machine"),
        ("VMware, Inc.", null),
        ("innotek GmbH", null),
        ("Oracle Corporation", "VirtualBox"),
        ("QEMU", null),
        ("Red Hat", "KVM"),
        ("Parallels Software International Inc.", null),
        ("Parallels International GmbH.", null),
        ("Xen", null),
    ];

    private static readonly string[] virtualBiosMakers = ["Hyper-V", "VirtualBox", "SeaBIOS", "Parallels", "Xen"];
    #endregion

    #region Static Methods
    /// <summary>
    /// A description of the virtual platform, or null when this looks like a physical PC.
    /// </summary>
    public static string? FindVirtualPlatform()
    {
        string maker = string.Empty;
        string model = string.Empty;
        bool hypervisor = false;

        using (ManagementObjectSearcher computer = new ManagementObjectSearcher("SELECT Manufacturer, Model, HypervisorPresent FROM Win32_ComputerSystem"))
        {
            foreach (ManagementBaseObject item in computer.Get())
            {
                using (item)
                {
                    maker = item["Manufacturer"] as string ?? string.Empty;
                    model = item["Model"] as string ?? string.Empty;
                    hypervisor = item["HypervisorPresent"] is true;
                }
            }
        }

        string biosMaker = string.Empty;
        string biosVersion = string.Empty;

        using (ManagementObjectSearcher bios = new ManagementObjectSearcher("SELECT Manufacturer, SMBIOSBIOSVersion FROM Win32_BIOS"))
        {
            foreach (ManagementBaseObject item in bios.Get())
            {
                using (item)
                {
                    biosMaker = item["Manufacturer"] as string ?? string.Empty;
                    biosVersion = item["SMBIOSBIOSVersion"] as string ?? string.Empty;
                }
            }
        }

        if (!hypervisor)
            return null;

        foreach ((string platformMaker, string? platformModel) in virtualPlatforms)
        {
            bool makerMatches = maker.Trim().Equals(platformMaker, StringComparison.OrdinalIgnoreCase);
            bool modelMatches = platformModel == null || model.Trim().Equals(platformModel, StringComparison.OrdinalIgnoreCase);

            if (makerMatches && modelMatches)
                return $"{maker.Trim()} {model.Trim()}";
        }

        if (virtualBiosMakers.Any(name => biosMaker.Contains(name, StringComparison.OrdinalIgnoreCase) || biosVersion.Contains(name, StringComparison.OrdinalIgnoreCase)))
            return $"{maker.Trim()} {model.Trim()} ({biosMaker.Trim()})";

        return null;
    }
    #endregion
}
