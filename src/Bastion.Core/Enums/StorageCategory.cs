namespace Bastion.Core.Enums;

/// <summary>
/// The kind of storage a finding belongs to. Each category has exactly one
/// detector, and the scan report totals sizes per category.
/// </summary>
public enum StorageCategory
{
    /// <summary>
    /// NuGet package folders and caches, at the locations the .NET tooling reports.
    /// </summary>
    NuGetCache,

    /// <summary>
    /// bin and obj folders that sit beside a project file.
    /// </summary>
    BuildOutput,

    /// <summary>
    /// Android emulator devices and the system images they boot from.
    /// </summary>
    AndroidEmulator,

    /// <summary>
    /// .NET SDK versions, workload and targeting packs, and Windows SDK versions
    /// that are older than the newest one installed.
    /// </summary>
    DeveloperKit,

    /// <summary>
    /// The temporary folder of the account running Bastion.
    /// </summary>
    TemporaryFiles,

    /// <summary>
    /// The part of the Windows component store that component cleanup can reclaim.
    /// </summary>
    ComponentStore,

    /// <summary>
    /// The page file and the hibernation file, compared with how much of them is used.
    /// </summary>
    SystemFile,

    /// <summary>
    /// Hyper-V and VMware virtual disks and checkpoints.
    /// </summary>
    VirtualMachine,

    /// <summary>
    /// Large game installs on the system drive.
    /// </summary>
    GameInstall,

    /// <summary>
    /// Folders that must never be cleaned, reported so their size is visible.
    /// </summary>
    ProtectedFolder,

    /// <summary>
    /// The Windows temporary folder, Windows\Temp.
    /// </summary>
    WindowsTemporaryFiles,

    /// <summary>
    /// The temporary folders of the other accounts on this computer.
    /// </summary>
    OtherUsersTemporaryFiles,

    /// <summary>
    /// Update files Windows no longer needs, removed only by Windows' own Update Cleanup
    /// and sized by the SoftwareDistribution\Download folder.
    /// </summary>
    WindowsUpdateLeftovers,

    /// <summary>
    /// Update parts Delivery Optimization keeps to share with other PCs, removed only by
    /// Windows' own Delivery Optimization cleanup.
    /// </summary>
    DeliveryOptimizationFiles,

    /// <summary>
    /// Windows Error Reporting reports and the crash dumps apps and Windows leave behind.
    /// </summary>
    ErrorReports,

    /// <summary>
    /// The account's thumbnail cache files, thumbcache_*.db, which Windows rebuilds.
    /// </summary>
    ThumbnailCache,

    /// <summary>
    /// The Recycle Bin of the account running Bastion, on every drive.
    /// </summary>
    RecycleBin,

    /// <summary>
    /// The cache folders of Edge, Chrome, Brave and Firefox. Never cookies, history,
    /// passwords, sessions or site storage.
    /// </summary>
    BrowserCache
}
