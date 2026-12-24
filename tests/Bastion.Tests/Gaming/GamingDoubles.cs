using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Gaming;

/// <summary>
/// A machine's processes for game session tests. Every change checks the session record
/// already holds it, and every call that opens a process is recorded.
/// </summary>
public sealed class FakeGameProcessSystem : IGameProcessSystem
{
    #region Fields
    private readonly Dictionary<int, FakeProcess> processes = [];
    #endregion

    #region Properties
    public int CurrentProcessId { get; set; } = 9000;

    public int ProcessorCount { get; set; } = 8;

    public List<string> Calls { get; } = [];

    /// <summary>
    /// Called before each change, to check it was written down first.
    /// </summary>
    public Action<string, int>? BeforeChange { get; set; }
    #endregion

    #region Public Methods
    public FakeProcess Add(int id, string path, int parent = 1000, int session = 1, int priority = ProcessTuning.NormalPriority, long startTime = 0)
    {
        FakeProcess process = new FakeProcess { ProcessId = id, Path = path, ParentProcessId = parent, SessionId = session, Priority = priority, StartTime = startTime == 0 ? 100 + id : startTime };
        processes[id] = process;
        return process;
    }

    public void Remove(int id)
    {
        processes.Remove(id);
    }

    public FakeProcess this[int id]
    {
        get
        {
            return processes[id];
        }
    }

    public IReadOnlyList<ProcessSnapshot> List(bool withUsage)
    {
        return processes.Values.Select(p => Snapshot(p, withUsage)).ToList();
    }

    public ProcessSnapshot? Describe(int processId)
    {
        Calls.Add($"describe {processId}");
        return processes.TryGetValue(processId, out FakeProcess? process) ? Snapshot(process, false) : null;
    }

    public bool IsRunning(int processId, long startTime)
    {
        return Match(processId, startTime) != null;
    }

    public ProcessTuning? ReadTuning(int processId, long startTime)
    {
        Calls.Add($"read {processId}");
        FakeProcess? process = Match(processId, startTime);
        if (process == null)
            return null;
        return new ProcessTuning { PriorityClass = process.Priority, ThrottleControl = process.ThrottleControl, ThrottleState = process.ThrottleState, CpuSets = process.CpuSets, IsCritical = process.IsCritical };
    }

    public bool SetPriority(int processId, long startTime, int priorityClass)
    {
        Calls.Add($"priority {processId} {priorityClass:x}");
        FakeProcess? process = Match(processId, startTime);
        if (process == null)
            return false;
        BeforeChange?.Invoke("priority", processId);
        process.Priority = priorityClass;
        return true;
    }

    public bool SetThrottling(int processId, long startTime, uint control, uint state)
    {
        Calls.Add($"throttle {processId} {control}/{state}");
        FakeProcess? process = Match(processId, startTime);
        if (process == null)
            return false;
        BeforeChange?.Invoke("throttle", processId);
        process.ThrottleControl = control;
        process.ThrottleState = state;
        return true;
    }

    public bool SetCpuSets(int processId, long startTime, IReadOnlyList<uint> cpuSets)
    {
        Calls.Add($"cpusets {processId} [{string.Join(",", cpuSets)}]");
        FakeProcess? process = Match(processId, startTime);
        if (process == null)
            return false;
        BeforeChange?.Invoke("cpusets", processId);
        process.CpuSets = cpuSets.ToList();
        return true;
    }
    #endregion

    #region Private Methods
    private FakeProcess? Match(int processId, long startTime)
    {
        if (!processes.TryGetValue(processId, out FakeProcess? process) || process.StartTime != startTime)
            return null;
        return process;
    }
    #endregion

    #region Static Methods
    private static ProcessSnapshot Snapshot(FakeProcess process, bool withUsage)
    {
        return new ProcessSnapshot
        {
            ProcessId = process.ProcessId,
            ParentProcessId = process.ParentProcessId,
            SessionId = process.SessionId,
            Name = System.IO.Path.GetFileName(process.Path),
            Path = process.Path,
            StartTime = process.StartTime,
            ProcessorTime = withUsage ? process.ProcessorTime : null,
            DiskBytes = withUsage ? process.DiskBytes : null
        };
    }
    #endregion
}

public sealed class FakeProcess
{
    #region Properties
    public int ProcessId { get; init; }

    public int ParentProcessId { get; init; }

    public int SessionId { get; init; }

    public required string Path { get; init; }

    public long StartTime { get; init; }

    public int Priority { get; set; }

    public uint ThrottleControl { get; set; }

    public uint ThrottleState { get; set; }

    public IReadOnlyList<uint> CpuSets { get; set; } = [];

    public bool IsCritical { get; set; }

    public TimeSpan ProcessorTime { get; set; }

    public long DiskBytes { get; set; }
    #endregion
}

public sealed class FixedCpuTopology : ICpuTopology
{
    #region Properties
    public IReadOnlyList<uint> EfficiencyCpuSets { get; set; } = [];

    public int PerformanceCoreCount { get; set; } = 8;

    public int EfficiencyCoreCount { get; set; }
    #endregion
}

public sealed class FixedGameLibrary : IGameLibrary
{
    #region Properties
    public List<RecognizedGame> Games { get; } = [];
    #endregion

    #region Public Methods
    public IReadOnlyList<RecognizedGame> GetGames(IReadOnlyList<string> addedGames)
    {
        return Games.Concat(addedGames.Select(path => new RecognizedGame { Name = System.IO.Path.GetFileNameWithoutExtension(path), Path = path, IsAddedByUser = true })).ToList();
    }
    #endregion
}

public sealed class RecordingAppCloser : IAppCloser
{
    #region Properties
    public List<int> Asked { get; } = [];
    #endregion

    #region Public Methods
    public bool AskToClose(int processId)
    {
        Asked.Add(processId);
        return true;
    }
    #endregion
}

public sealed class FixedSecurityProducts : ISecurityProductSource
{
    #region Properties
    public List<string> Folders { get; } = [];
    #endregion

    #region Public Methods
    public IReadOnlyList<string> GetProductFolders()
    {
        return Folders;
    }
    #endregion
}

public sealed class FixedGamingCatalog : IGamingCatalogSource
{
    #region Properties
    public GamingCatalog Catalog { get; set; } = new GamingCatalog
    {
        NeverTouch = ["dwm.exe", "audiodg.exe", "explorer.exe"],
        AntiCheat = ["EasyAntiCheat.exe"],
        Antivirus = ["MsMpEng.exe"],
        Launchers = ["steam.exe"],
        StoppableServices = ["WSearch"],
        Suggestions = [new ProgramSuggestion { Program = "sync.exe", Text = "Pause syncing while you play." }]
    };
    #endregion

    #region Public Methods
    public GamingCatalog Load()
    {
        return Catalog;
    }
    #endregion
}

/// <summary>
/// A foreground watcher the test drives by hand.
/// </summary>
public sealed class FakeForegroundWatcher : IForegroundWatcher
{
    #region Properties
    public bool IsWatching { get; private set; }

    public Func<int, bool>? FollowSize { get; private set; }
    #endregion

    #region Events
    public event EventHandler<ForegroundWindow>? Changed;
    #endregion

    #region Public Methods
    public void StartWatching(Func<int, bool> followSize)
    {
        FollowSize = followSize;
        IsWatching = true;
    }

    public void StopWatching()
    {
        IsWatching = false;
    }

    public void Show(ForegroundWindow window)
    {
        Changed?.Invoke(this, window);
    }

    public void Dispose()
    {
        IsWatching = false;
    }
    #endregion
}

/// <summary>
/// A session host that records what it was asked to do.
/// </summary>
public sealed class RecordingSessionHost : IGameSessionHost
{
    #region Properties
    public GameSessionEngine Engine
    {
        get
        {
            throw new NotSupportedException("The recording host has no engine.");
        }
    }

    public bool IsRunning { get; private set; }

    public bool LockTaken { get; set; }

    public List<string> Calls { get; } = [];
    #endregion

    #region Events
    public event EventHandler? Changed;
    #endregion

    #region Public Methods
    public bool StartSessions(bool wait)
    {
        Calls.Add(wait ? "start waiting" : "start");
        if (LockTaken && !wait)
            return false;
        IsRunning = true;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void StopSessions()
    {
        Calls.Add("stop");
        IsRunning = false;
    }

    public int? RepairNow()
    {
        Calls.Add("repair");
        return null;
    }

    public void Refresh()
    {
        lock (Calls)
            Calls.Add("refresh");
    }
    #endregion
}
