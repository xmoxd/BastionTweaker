using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// What Unlock refuses. Paths: anything inside the Windows folder or Program Files, the
/// cleaner's protected folders, Bastion's own folders and the root of a drive, judged on the
/// path as chosen and on the final path Windows resolves it to, so a link into one of them
/// is refused too. Processes: those Windows needs to keep running, the antivirus and Bastion
/// itself. The process checks run again at the moment of every action.
/// </summary>
public sealed class UnlockPolicy
{
    #region Static Fields
    /// <summary>
    /// Processes Windows needs to keep running, by image name. Windows also marks most of
    /// them critical, which is checked separately.
    /// </summary>
    private static readonly HashSet<string> criticalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Idle", "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe", "lsass.exe", "LsaIso.exe", "svchost.exe",
        "fontdrvhost.exe", "dwm.exe", "Memory Compression", "MemCompression", "lsm.exe", "spoolsv.exe", "audiodg.exe", "conhost.exe", "sihost.exe", "ctfmon.exe"
    };

    private static readonly HashSet<string> antivirusNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "MsMpEng.exe", "NisSrv.exe", "MpDefenderCoreService.exe", "MpCopyAccelerator.exe", "MsSense.exe", "SenseCncProxy.exe", "SecurityHealthService.exe", "SecurityHealthSystray.exe", "smartscreen.exe", "MpCmdRun.exe"
    };

    private static readonly HashSet<string> bastionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "BastionTweaker.exe", "Bastion.Agent.exe", "Bastion.exe"
    };
    #endregion

    #region Fields
    private readonly UnlockLocations locations;
    #endregion

    public UnlockPolicy(UnlockLocations locations)
    {
        this.locations = locations;
    }

    #region Public Methods
    /// <summary>
    /// Null when the path may be unlocked; checked on the chosen path and its final path.
    /// </summary>
    public UnlockRefusal? CheckPath(string path, string finalPath)
    {
        return CheckOnePath(StoragePath.Normalize(finalPath)) ?? CheckOnePath(StoragePath.Normalize(path));
    }

    /// <summary>
    /// Null when Bastion may close, end or stop this holder.
    /// </summary>
    public UnlockRefusal? CheckProcess(IHeldProcess process)
    {
        string imageName = process.ImagePath == null ? process.Name : Path.GetFileName(process.ImagePath);

        if (process.ProcessId == locations.BastionProcessId || process.ProcessId <= 4 || bastionNames.Contains(imageName) || IsInside(process.ImagePath, locations.BastionFolders))
            return new UnlockRefusal(UnlockRefusalReason.Bastion, process.Name);

        if (antivirusNames.Contains(imageName) || IsInside(process.ImagePath, locations.AntivirusFolders))
            return new UnlockRefusal(UnlockRefusalReason.Antivirus, process.Name);

        if (process.IsCritical || (process.Kind != HolderKind.Service && criticalNames.Contains(imageName)))
            return new UnlockRefusal(UnlockRefusalReason.CriticalProcess, process.Name);

        if (!process.CanAct)
            return new UnlockRefusal(UnlockRefusalReason.NoAccess, process.Name);

        return null;
    }
    #endregion

    #region Private Methods
    private UnlockRefusal? CheckOnePath(string path)
    {
        string? root = Path.GetPathRoot(path);

        if (root == null || string.Equals(StoragePath.Normalize(root), path, StringComparison.OrdinalIgnoreCase))
            return new UnlockRefusal(UnlockRefusalReason.DriveRoot, path);

        if (StoragePath.Overlaps(path, locations.WindowsDirectory))
            return new UnlockRefusal(UnlockRefusalReason.WindowsFolder, locations.WindowsDirectory);

        foreach (string programFiles in locations.ProgramFilesFolders)
        {
            if (StoragePath.Overlaps(path, programFiles))
                return new UnlockRefusal(UnlockRefusalReason.ProgramFiles, programFiles);
        }

        foreach (ProtectedFolder folder in locations.ProtectedFolders)
        {
            if (StoragePath.Overlaps(path, folder.Path))
                return new UnlockRefusal(UnlockRefusalReason.ProtectedFolder, folder.Path);
        }

        foreach (string folder in locations.BastionFolders)
        {
            if (StoragePath.Overlaps(path, folder))
                return new UnlockRefusal(UnlockRefusalReason.BastionFiles, folder);
        }

        return null;
    }
    #endregion

    #region Static Methods
    private static bool IsInside(string? path, IReadOnlyList<string> folders)
    {
        return path != null && folders.Any(folder => StoragePath.IsSameOrInside(path, folder));
    }
    #endregion
}
