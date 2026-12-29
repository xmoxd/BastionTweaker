using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// What a game session may touch and when a background program counts as busy.
///
/// A program is never touched when it is the game, started by the game, or installed in the
/// game's folder; when it runs in another Windows session; when it is Bastion itself; when
/// the catalog lists it as part of Windows, a launcher, anti-cheat or antivirus software;
/// when it is inside the folder of an antivirus product registered with Windows Security;
/// when its path cannot be read; or when the person put it on the "never hold back" list.
/// These rules win over the "always hold back" list.
/// </summary>
public static class GameSessionRules
{
    #region Constants
    /// <summary>
    /// How often a session samples background programs and checks the game.
    /// </summary>
    public const int SampleSeconds = 5;

    /// <summary>
    /// Processor use, in cores, from which a program counts as busy.
    /// </summary>
    public const double BusyCores = 0.5;

    /// <summary>
    /// Disk input and output per second from which a program counts as busy.
    /// </summary>
    public const long BusyDiskBytesPerSecond = 8L * 1024 * 1024;

    /// <summary>
    /// How many samples in a row a program must be busy before it is held back: about ten
    /// seconds, so a short burst is left alone.
    /// </summary>
    public const int SustainedSamples = 2;

    /// <summary>
    /// How many programs the summary lists.
    /// </summary>
    public const int SummaryCount = 5;
    #endregion

    #region Static Fields
    private static readonly string[] bastionPrograms = ["BastionTweaker.exe", "Bastion.Background.exe", "Bastion.Agent.exe", "Bastion.exe"];
    #endregion

    #region Public Methods
    /// <summary>
    /// True when the list names the program, by full path (an entry with a folder) or by
    /// file name.
    /// </summary>
    public static bool IsListed(ProcessSnapshot process, IEnumerable<string> entries)
    {
        foreach (string entry in entries)
        {
            string trimmed = entry.Trim();
            if (trimmed.Length == 0)
                continue;

            if (trimmed.Contains('\\', StringComparison.Ordinal))
            {
                if (process.Path != null && string.Equals(StoragePath.Normalize(process.Path), StoragePath.Normalize(trimmed), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            else if (string.Equals(process.Name, trimmed, StringComparison.OrdinalIgnoreCase) || (process.Path != null && string.Equals(Path.GetFileName(process.Path), trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The game, every process it started (and those they started), and every process
    /// running from the game's folder.
    /// </summary>
    public static HashSet<int> GameFamily(IReadOnlyList<ProcessSnapshot> processes, int gameProcessId, long gameStartTime, string gameFolder)
    {
        Dictionary<int, ProcessSnapshot> byId = new Dictionary<int, ProcessSnapshot>();
        foreach (ProcessSnapshot process in processes)
            byId.TryAdd(process.ProcessId, process);

        HashSet<int> family = [gameProcessId];
        foreach (ProcessSnapshot process in processes)
        {
            if (process.Path != null && StoragePath.IsSameOrInside(process.Path, gameFolder))
            {
                family.Add(process.ProcessId);
                continue;
            }

            if (DescendsFrom(process, gameProcessId, gameStartTime, byId))
                family.Add(process.ProcessId);
        }

        return family;
    }

    public static bool IsProtected(ProcessSnapshot process, SessionProtection protection)
    {
        if (process.ProcessId <= 4 || process.ProcessId == protection.OwnProcessId)
            return true;
        if (protection.GameFamily.Contains(process.ProcessId))
            return true;
        if (process.SessionId != protection.GameSessionId)
            return true;
        if (process.Path == null || process.StartTime == 0)
            return true;
        if (StoragePath.IsSameOrInside(process.Path, protection.GameFolder))
            return true;
        if (IsListed(process, bastionPrograms))
            return true;

        GamingCatalog catalog = protection.Catalog;
        if (IsListed(process, catalog.NeverTouch) || IsListed(process, catalog.AntiCheat) || IsListed(process, catalog.Antivirus) || IsListed(process, catalog.Launchers))
            return true;
        if (protection.AntivirusFolders.Any(folder => StoragePath.IsSameOrInside(process.Path, folder)))
            return true;

        return IsListed(process, protection.NeverHoldBack);
    }

    /// <summary>
    /// True when the processor time or disk bytes used between two samples make the program
    /// busy.
    /// </summary>
    public static bool IsBusy(TimeSpan processorUsed, long diskBytes, TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero)
            return false;
        if (processorUsed.TotalSeconds / interval.TotalSeconds >= BusyCores)
            return true;
        return diskBytes / interval.TotalSeconds >= BusyDiskBytesPerSecond;
    }

    /// <summary>
    /// The folder a recognised game lives in: its install folder, or the folder of a program
    /// the person added.
    /// </summary>
    public static string GameFolder(RecognizedGame game)
    {
        if (game.IsAddedByUser)
            return Path.GetDirectoryName(game.Path) ?? game.Path;
        return game.Path;
    }

    /// <summary>
    /// The recognised game a program belongs to, or null.
    /// </summary>
    public static RecognizedGame? Recognize(string? programPath, IReadOnlyList<RecognizedGame> games)
    {
        if (string.IsNullOrWhiteSpace(programPath))
            return null;

        foreach (RecognizedGame game in games)
        {
            if (game.IsAddedByUser)
            {
                if (string.Equals(StoragePath.Normalize(programPath), StoragePath.Normalize(game.Path), StringComparison.OrdinalIgnoreCase))
                    return game;
            }
            else if (StoragePath.IsSameOrInside(programPath, game.Path))
            {
                return game;
            }
        }

        return null;
    }
    #endregion

    #region Private Methods
    private static bool DescendsFrom(ProcessSnapshot process, int ancestorId, long ancestorStart, Dictionary<int, ProcessSnapshot> byId)
    {
        ProcessSnapshot current = process;
        HashSet<int> seen = [];
        while (seen.Add(current.ProcessId))
        {
            if (current.ParentProcessId == ancestorId)
                return ancestorStart == 0 || current.StartTime == 0 || current.StartTime >= ancestorStart;
            if (!byId.TryGetValue(current.ParentProcessId, out ProcessSnapshot? parent))
                return false;
            // A parent that started after its child is a different process reusing the id.
            if (parent.StartTime != 0 && current.StartTime != 0 && parent.StartTime > current.StartTime)
                return false;
            current = parent;
        }

        return false;
    }
    #endregion
}
