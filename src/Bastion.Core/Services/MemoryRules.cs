using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Which processes freeing memory may trim, and which apps are worth closing for more.
///
/// Trimming asks a process to give back the memory it is not using right now. Windows keeps
/// those pages close by and brings them back the moment the process touches them, so
/// nothing is lost and nothing is closed. It is skipped for the app in front, for Bastion,
/// for security software and anti-cheat (which may treat it as tampering) and for the
/// desktop and sound programs, where bringing pages back shows as a stutter.
///
/// The apps to close are the person's own programs in this sign-in, grouped by program
/// file, using at least <see cref="MinimumSuggestedBytes"/>. Windows' own programs are
/// never listed: closing Explorer or the Start menu frees little and breaks the desktop.
/// </summary>
public static class MemoryRules
{
    #region Constants
    /// <summary>
    /// The least an app must use to be worth closing: 150 MB.
    /// </summary>
    public const long MinimumSuggestedBytes = 150L * 1024 * 1024;

    /// <summary>
    /// How many apps the list shows.
    /// </summary>
    public const int SuggestionCount = 8;

    /// <summary>
    /// From this share of memory in use, Bastion calls memory high.
    /// </summary>
    public const double HighPercent = 85d;
    #endregion

    #region Static Fields
    private static readonly string[] bastionPrograms = ["BastionTweaker.exe", "Bastion.Background.exe", "Bastion.Agent.exe", "Bastion.exe"];

    private static readonly string[] neverTrim = ["dwm.exe", "audiodg.exe", "csrss.exe", "smss.exe", "wininit.exe", "winlogon.exe", "lsass.exe", "services.exe", "System", "Registry", "Memory Compression", "MemCompression"];
    #endregion

    #region Public Methods
    public static bool CanTrim(ProcessMemory process, MemoryProtection protection)
    {
        if (process.ProcessId <= 4 || process.ProcessId == protection.OwnProcessId || process.ProcessId == protection.ForegroundProcessId)
            return false;
        if (process.StartTime == 0)
            return false;

        ProcessSnapshot snapshot = Snapshot(process);
        if (GameSessionRules.IsListed(snapshot, neverTrim) || GameSessionRules.IsListed(snapshot, bastionPrograms))
            return false;

        return !IsSecurityOrAntiCheat(snapshot, protection);
    }

    /// <summary>
    /// The apps using the most memory that the person could close, largest first.
    /// </summary>
    public static IReadOnlyList<MemoryApp> Suggest(IReadOnlyList<ProcessMemory> processes, MemoryProtection protection)
    {
        List<MemoryApp> apps = processes
            .Where(process => CanSuggest(process, protection))
            .GroupBy(process => StoragePath.Normalize(process.Path!), StringComparer.OrdinalIgnoreCase)
            .Select(group => new MemoryApp { Name = NameOf(group.ToList()), Path = group.First().Path!, Processes = group.OrderByDescending(process => process.PrivateBytes).ToList() })
            .Where(app => app.Bytes >= MinimumSuggestedBytes)
            .OrderByDescending(app => app.Bytes)
            .Take(SuggestionCount)
            .ToList();

        return apps;
    }
    #endregion

    #region Private Methods
    private static bool CanSuggest(ProcessMemory process, MemoryProtection protection)
    {
        if (process.ProcessId <= 4 || process.ProcessId == protection.OwnProcessId)
            return false;
        if (process.SessionId != protection.SessionId || process.Path == null || process.StartTime == 0)
            return false;
        if (StoragePath.IsSameOrInside(process.Path, protection.WindowsFolder))
            return false;

        ProcessSnapshot snapshot = Snapshot(process);
        if (GameSessionRules.IsListed(snapshot, bastionPrograms) || GameSessionRules.IsListed(snapshot, protection.Catalog.NeverTouch))
            return false;

        return !IsSecurityOrAntiCheat(snapshot, protection);
    }

    private static bool IsSecurityOrAntiCheat(ProcessSnapshot snapshot, MemoryProtection protection)
    {
        if (GameSessionRules.IsListed(snapshot, protection.Catalog.AntiCheat) || GameSessionRules.IsListed(snapshot, protection.Catalog.Antivirus))
            return true;

        return snapshot.Path != null && protection.AntivirusFolders.Any(folder => StoragePath.IsSameOrInside(snapshot.Path, folder));
    }

    private static string NameOf(List<ProcessMemory> processes)
    {
        string? described = processes.Select(process => process.Description?.Trim()).FirstOrDefault(description => !string.IsNullOrEmpty(description));
        if (described != null)
            return described;

        return Path.GetFileNameWithoutExtension(processes[0].Path ?? processes[0].Name);
    }

    private static ProcessSnapshot Snapshot(ProcessMemory process)
    {
        return new ProcessSnapshot { ProcessId = process.ProcessId, Name = process.Name, Path = process.Path, StartTime = process.StartTime, SessionId = process.SessionId };
    }
    #endregion
}
