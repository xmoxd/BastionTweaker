using Stopwatch = System.Diagnostics.Stopwatch;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// Gaming on the fictional PC: the four games of the Figma frames, a hybrid processor with
/// 8 performance and 16 efficiency cores, and a handful of background programs whose
/// processor and disk use grow with the clock. Nothing here touches a real process.
///
/// With --sample-game-session, Adventure Works Racing comes to the front a second after
/// sessions start, so the page shows a live session.
/// </summary>
public sealed class SampleGameMachine : IGameProcessSystem, IForegroundWatcher, ICpuTopology, IActiveSessionStore, IAppCloser, ISecurityProductSource, IGameLibrary
{
    #region Constants
    public const string SessionSwitch = "--sample-game-session";
    public const string AlwaysOneDrive = @"C:\Program Files\Microsoft OneDrive\OneDrive.exe";
    public const string AlwaysTeams = @"C:\Users\alex\AppData\Local\Microsoft\Teams\Microsoft Teams.exe";
    public const string NeverRecorder = @"C:\Program Files\Litware\Recorder\Litware Recorder.exe";
    public const string AddedGame = @"E:\Games\ASH Rally\ashrally.exe";
    private const int GameProcessId = 4100;
    private const int SessionId = 1;
    private const int LogicalProcessors = 32;
    private const int FirstEfficiencyCpuSet = 0x110;
    private const long MegaByte = 1024L * 1024L;
    private const string SteamGameFolder = @"D:\SteamLibrary\steamapps\common\Adventure Works Racing";
    #endregion

    #region Static Fields
    private static readonly SampleProgram[] programs =
    [
        new SampleProgram(GameProcessId, "AWRacing.exe", SteamGameFolder + @"\AWRacing.exe", 6.0, 20 * MegaByte),
        new SampleProgram(5200, "Contoso Sync.exe", @"C:\Users\alex\AppData\Local\Contoso\Sync\Contoso Sync.exe", 1.4, 3 * MegaByte),
        new SampleProgram(5300, "Fabrikam Updater.exe", @"C:\Program Files\Fabrikam\Updater\Fabrikam Updater.exe", 1.1, 2 * MegaByte),
        new SampleProgram(5400, "OneDrive.exe", AlwaysOneDrive, 0.3, MegaByte),
        new SampleProgram(5500, "Microsoft Teams.exe", AlwaysTeams, 0.2, MegaByte / 4),
        new SampleProgram(5600, "Northwind Indexer.exe", @"C:\Program Files\Northwind\Indexer\Northwind Indexer.exe", 0.1, 12 * MegaByte),
        new SampleProgram(5700, "Litware Recorder.exe", NeverRecorder, 0.8, 6 * MegaByte),
        new SampleProgram(5800, "explorer.exe", @"C:\Windows\explorer.exe", 0.05, 0)
    ];
    #endregion

    #region Fields
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Lock gate = new Lock();
    private readonly Dictionary<int, ProcessTuning> tunings = [];
    private readonly bool startSession;
    private ActiveSession? stored;
    private bool hasStarted;
    #endregion

    #region Properties
    public int CurrentProcessId
    {
        get
        {
            return Environment.ProcessId;
        }
    }

    public int ProcessorCount
    {
        get
        {
            return LogicalProcessors;
        }
    }

    public IReadOnlyList<uint> EfficiencyCpuSets
    {
        get
        {
            return Enumerable.Range(FirstEfficiencyCpuSet, 16).Select(id => (uint)id).ToList();
        }
    }

    public int PerformanceCoreCount
    {
        get
        {
            return 8;
        }
    }

    public int EfficiencyCoreCount
    {
        get
        {
            return 16;
        }
    }
    #endregion

    #region Events
    public event EventHandler<ForegroundWindow>? Changed;
    #endregion

    public SampleGameMachine()
    {
        startSession = Environment.GetCommandLineArgs().Any(argument => string.Equals(argument, SessionSwitch, StringComparison.OrdinalIgnoreCase));
    }

    #region Public Methods
    public IReadOnlyList<ProcessSnapshot> List(bool withUsage)
    {
        double seconds = clock.Elapsed.TotalSeconds;
        return programs.Select(program => Snapshot(program, withUsage, seconds)).ToList();
    }

    public ProcessSnapshot? Describe(int processId)
    {
        SampleProgram? program = programs.FirstOrDefault(candidate => candidate.ProcessId == processId);
        return program == null ? null : Snapshot(program, false, 0);
    }

    public bool IsRunning(int processId, long startTime)
    {
        return programs.Any(program => program.ProcessId == processId && program.StartTime == startTime);
    }

    public ProcessTuning? ReadTuning(int processId, long startTime)
    {
        if (!IsRunning(processId, startTime))
            return null;

        lock (gate)
        {
            return tunings.TryGetValue(processId, out ProcessTuning? tuning) ? tuning : new ProcessTuning { PriorityClass = ProcessTuning.NormalPriority };
        }
    }

    public bool SetPriority(int processId, long startTime, int priorityClass)
    {
        return Change(processId, startTime, tuning => new ProcessTuning { PriorityClass = priorityClass, ThrottleControl = tuning.ThrottleControl, ThrottleState = tuning.ThrottleState, CpuSets = tuning.CpuSets });
    }

    public bool SetThrottling(int processId, long startTime, uint control, uint state)
    {
        return Change(processId, startTime, tuning => new ProcessTuning { PriorityClass = tuning.PriorityClass, ThrottleControl = control, ThrottleState = state, CpuSets = tuning.CpuSets });
    }

    public bool SetCpuSets(int processId, long startTime, IReadOnlyList<uint> cpuSets)
    {
        return Change(processId, startTime, tuning => new ProcessTuning { PriorityClass = tuning.PriorityClass, ThrottleControl = tuning.ThrottleControl, ThrottleState = tuning.ThrottleState, CpuSets = cpuSets });
    }

    public void StartWatching(Func<int, bool> followSize)
    {
        if (!startSession || hasStarted)
            return;

        hasStarted = true;
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            Changed?.Invoke(this, new ForegroundWindow { Handle = 1, ProcessId = GameProcessId, CoversMonitor = true });
        });
    }

    public void StopWatching()
    {
    }

    public ActiveSession? Read()
    {
        lock (gate)
        {
            return stored;
        }
    }

    public void Write(ActiveSession session)
    {
        lock (gate)
        {
            stored = session;
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            stored = null;
        }
    }

    public bool AskToClose(int processId)
    {
        return true;
    }

    public IReadOnlyList<string> GetProductFolders()
    {
        return [];
    }

    public IReadOnlyList<RecognizedGame> GetGames(IReadOnlyList<string> addedGames)
    {
        List<RecognizedGame> games =
        [
            new RecognizedGame { Name = "Adventure Works Racing", Path = SteamGameFolder, Source = "Steam" },
            new RecognizedGame { Name = "Tailspin Flight Pro", Path = @"C:\Program Files\Epic Games\TailspinFlight", Source = "Epic Games" },
            new RecognizedGame { Name = "Northwind Legends", Path = @"C:\XboxGames\Northwind Legends", Source = "Xbox" }
        ];

        foreach (string added in addedGames)
            games.Add(new RecognizedGame { Name = NameOfAdded(added), Path = added, IsAddedByUser = true });

        return games;
    }

    public void Dispose()
    {
    }
    #endregion

    #region Private Methods
    private bool Change(int processId, long startTime, Func<ProcessTuning, ProcessTuning> change)
    {
        ProcessTuning? current = ReadTuning(processId, startTime);
        if (current == null)
            return false;

        lock (gate)
        {
            tunings[processId] = change(current);
        }

        return true;
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The settings the fictional PC starts with: sessions on, two programs always held
    /// back, one never, and the game the person added.
    /// </summary>
    public static GameSessionSettings Settings()
    {
        return new GameSessionSettings
        {
            Mode = GameSessionMode.On,
            HoldBackPrograms = true,
            UseEfficiencyCores = true,
            PauseScans = true,
            StopManualServices = false,
            AddedGames = [AddedGame],
            AlwaysHoldBack = [AlwaysOneDrive, AlwaysTeams],
            NeverHoldBack = [NeverRecorder]
        };
    }

    /// <summary>
    /// The last session the Figma frame shows: Adventure Works Racing for 1 hour 52 minutes,
    /// ending three hours ago.
    /// </summary>
    public static ActivityRecord LastSession(DateTimeOffset now)
    {
        DateTimeOffset ended = now.AddHours(-3);
        DateTimeOffset started = ended.AddMinutes(-112);
        string[] heldBack = ["Contoso Sync.exe", "Fabrikam Updater.exe", "OneDrive.exe", "Microsoft Teams.exe", "Northwind Indexer.exe", "Contoso Assistant.exe", "Fabrikam Telemetry.exe", "Tailspin Helper.exe", "Wide World Backup.exe", "Woodgrove Agent.exe", "Proseware Notes.exe", "Litware Mail.exe", "Adatum Photos.exe", "Fourth Coffee Chat.exe"];
        GameSessionSummary summary = new GameSessionSummary
        {
            GameName = "Adventure Works Racing",
            GamePath = SteamGameFolder + @"\AWRacing.exe",
            StartedAt = started,
            EndedAt = ended,
            RestoredAt = ended.AddMinutes(2),
            HeldBack = heldBack,
            OnEfficiencyCores = 3,
            EndReason = SessionEndReason.GameClosed,
            Busiest =
            [
                Usage("Contoso Sync.exe", 0.062, 1_503_238_554L, "Starts at sign-in. You can turn it off on the Startup page."),
                Usage("Fabrikam Updater.exe", 0.048, 859_832_320L, "Checks for updates every hour. Its own settings can make it check less often."),
                Usage("OneDrive.exe", 0.021, 671_088_640L, "Pause syncing from its icon in the taskbar while you play."),
                Usage("Microsoft Teams.exe", 0.013, 100_663_296L, null)
            ]
        };
        return new ActivityRecord { Id = Guid.NewGuid().ToString("N"), Kind = ActivityKind.GameSession, At = ended, Session = summary };
    }

    private static ProgramUsage Usage(string name, double share, long diskBytes, string? suggestion)
    {
        return new ProgramUsage { Name = name, ProcessorShare = share, DiskBytes = diskBytes, WasHeldBack = true, Changes = [SessionChangeKind.Priority, SessionChangeKind.EfficiencyMode], Suggestion = suggestion };
    }

    private static string NameOfAdded(string path)
    {
        if (string.Equals(path, AddedGame, StringComparison.OrdinalIgnoreCase))
            return "Alpine Ski House Rally";

        return Path.GetFileNameWithoutExtension(path);
    }

    private static ProcessSnapshot Snapshot(SampleProgram program, bool withUsage, double seconds)
    {
        return new ProcessSnapshot
        {
            ProcessId = program.ProcessId,
            SessionId = SessionId,
            Name = program.Name,
            Path = program.Path,
            StartTime = program.StartTime,
            ProcessorTime = withUsage ? TimeSpan.FromSeconds(program.Cores * seconds) : null,
            DiskBytes = withUsage ? (long)(program.DiskBytesPerSecond * seconds) : null
        };
    }
    #endregion

    /// <summary>
    /// A fictional program: how many cores it keeps busy and how much it reads and writes a
    /// second.
    /// </summary>
    private sealed record SampleProgram(int ProcessId, string Name, string Path, double Cores, long DiskBytesPerSecond)
    {
        public long StartTime
        {
            get
            {
                return 133_000_000_000_000_000L + ProcessId;
            }
        }
    }
}
