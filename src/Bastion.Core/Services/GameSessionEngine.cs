using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Runs game sessions: holds back busy background programs while a recognised game covers
/// the screen, and puts everything back afterwards.
///
/// A session starts when a recognised game's window comes to the front covering its whole
/// monitor. While it runs, <see cref="Tick"/> is called every few seconds: it checks the game
/// is still running, ends the session when the game has been in the background for the set
/// time, and samples background programs. A program that stays busy for about ten seconds is
/// held back then, whenever that happens during the session; programs on the "always" list
/// are held back as soon as they are seen. Every change is written to the protected session
/// record before it is made, so <see cref="Repair"/> can put it back after a crash or
/// restart. A program is put back only when its process id and start time still match.
///
/// The engine never touches the game or anything it started, never asks for more than
/// limited query access to the game, and never ends a process: apps on the "close" list are
/// asked to close the way closing their window does.
/// </summary>
public sealed class GameSessionEngine
{
    #region Constants
    private const uint ExecutionSpeedThrottling = 0x1;
    #endregion

    #region Fields
    private readonly IGameLibrary library;
    private readonly IGameProcessSystem processes;
    private readonly ICpuTopology topology;
    private readonly IActiveSessionStore store;
    private readonly IServiceSource serviceSource;
    private readonly IServiceController serviceController;
    private readonly IAppCloser appCloser;
    private readonly ISecurityProductSource securityProducts;
    private readonly IGamingCatalogSource catalogSource;
    private readonly IActivityJournal activity;
    private readonly ISettingsStore settingsStore;
    private readonly TimeProvider timeProvider;
    private readonly Lock gate = new Lock();
    private readonly Dictionary<(int, long), ProgramTracker> trackers = [];
    private ActiveSession? active;
    private GameSessionSettings settings = new GameSessionSettings();
    private SessionProtection? protection;
    private RecognizedGame? game;
    private DateTimeOffset? backgroundSince;
    private DateTimeOffset lastSample;
    private IReadOnlyList<RecognizedGame>? games;
    #endregion

    #region Properties
    public bool IsActive
    {
        get
        {
            lock (gate)
            {
                return active != null;
            }
        }
    }

    /// <summary>
    /// The running session's record, or null when there is none.
    /// </summary>
    public ActiveSession? Current
    {
        get
        {
            lock (gate)
            {
                return active;
            }
        }
    }
    #endregion

    #region Events
    public event EventHandler<ActiveSession>? SessionStarted;

    public event EventHandler<GameSessionSummary>? SessionEnded;
    #endregion

    public GameSessionEngine(IGameLibrary library, IGameProcessSystem processes, ICpuTopology topology, IActiveSessionStore store, IServiceSource serviceSource, IServiceController serviceController, IAppCloser appCloser, ISecurityProductSource securityProducts, IGamingCatalogSource catalogSource, IActivityJournal activity, ISettingsStore settingsStore, TimeProvider timeProvider)
    {
        this.library = library;
        this.processes = processes;
        this.topology = topology;
        this.store = store;
        this.serviceSource = serviceSource;
        this.serviceController = serviceController;
        this.appCloser = appCloser;
        this.securityProducts = securityProducts;
        this.catalogSource = catalogSource;
        this.activity = activity;
        this.settingsStore = settingsStore;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    /// <summary>
    /// Reads the settings and the game library again, such as after the person changed them.
    /// </summary>
    public void Refresh()
    {
        lock (gate)
        {
            settings = settingsStore.Load().Gaming;
            games = library.GetGames(settings.AddedGames);
        }
    }

    /// <summary>
    /// True when the process runs a recognised game, which the foreground watcher then
    /// follows for size changes.
    /// </summary>
    public bool IsGameProcess(int processId)
    {
        ProcessSnapshot? process = processes.Describe(processId);
        lock (gate)
        {
            return process != null && GameSessionRules.Recognize(process.Path, Games()) != null;
        }
    }

    public void OnForeground(ForegroundWindow window)
    {
        lock (gate)
        {
            if (active == null)
            {
                if (!window.CoversMonitor || settings.Mode == GameSessionMode.Off)
                    return;

                ProcessSnapshot? process = processes.Describe(window.ProcessId);
                RecognizedGame? found = process == null ? null : GameSessionRules.Recognize(process.Path, Games());
                if (process == null || found == null)
                    return;

                Start(found, process);
                return;
            }

            if (protection != null && protection.GameFamily.Contains(window.ProcessId))
            {
                backgroundSince = null;
                return;
            }

            ProcessSnapshot? front = processes.Describe(window.ProcessId);
            if (front?.Path != null && game != null && StoragePath.IsSameOrInside(front.Path, GameSessionRules.GameFolder(game)))
            {
                backgroundSince = null;
                return;
            }

            backgroundSince ??= timeProvider.GetUtcNow();
        }
    }

    /// <summary>
    /// Called every few seconds while a session runs.
    /// </summary>
    public void Tick()
    {
        lock (gate)
        {
            if (active == null)
                return;

            if (!processes.IsRunning(active.GameProcessId, active.GameStartTime))
            {
                End(SessionEndReason.GameClosed);
                return;
            }

            DateTimeOffset now = timeProvider.GetUtcNow();
            if (backgroundSince != null && now - backgroundSince.Value >= TimeSpan.FromSeconds(settings.RestoreAfterSeconds))
            {
                End(SessionEndReason.InBackground);
                return;
            }

            Sample(now);
        }
    }

    /// <summary>
    /// Ends the running session and puts everything back. Returns the summary, or null when
    /// no session was running.
    /// </summary>
    public GameSessionSummary? Stop()
    {
        lock (gate)
        {
            if (active == null)
                return null;
            return End(SessionEndReason.Stopped);
        }
    }

    /// <summary>
    /// Puts back what an interrupted session changed, when the record of one is left from a
    /// crash or restart, and writes the repair to History. Returns how many changes were put
    /// back, or null when there was nothing to repair.
    /// </summary>
    public int? Repair()
    {
        lock (gate)
        {
            if (active != null)
                return null;

            ActiveSession? left = store.Read();
            if (left == null)
                return null;

            (int restored, int alreadyClosed) = Restore(left);
            DateTimeOffset now = timeProvider.GetUtcNow();
            GameSessionSummary summary = new GameSessionSummary { GameName = left.GameName, GamePath = left.GamePath, StartedAt = left.StartedAt, EndedAt = now, RestoredAt = now, HeldBack = HeldBackNames(left), AlreadyClosed = alreadyClosed, EndReason = SessionEndReason.Stopped };
            activity.Write(new ActivityRecord { Id = Guid.NewGuid().ToString("N"), Kind = ActivityKind.SessionRepaired, At = now, Session = summary, Path = left.GamePath, Restored = restored });
            store.Clear();
            return restored;
        }
    }
    #endregion

    #region Private Methods
    private IReadOnlyList<RecognizedGame> Games()
    {
        games ??= library.GetGames(settings.AddedGames);
        return games;
    }

    private void Start(RecognizedGame found, ProcessSnapshot gameProcess)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        game = found;
        backgroundSince = null;
        trackers.Clear();
        active = new ActiveSession { Id = Guid.NewGuid().ToString("N"), GameName = found.Name, GamePath = gameProcess.Path ?? found.Path, GameProcessId = gameProcess.ProcessId, GameStartTime = gameProcess.StartTime, StartedAt = now, ScansPaused = settings.PauseScans };
        // Written before anything changes, so a crash from here on is repaired.
        store.Write(active);

        IReadOnlyList<ProcessSnapshot> running = processes.List(true);
        string gameFolder = GameSessionRules.GameFolder(found);
        protection = new SessionProtection
        {
            OwnProcessId = processes.CurrentProcessId,
            GameSessionId = gameProcess.SessionId,
            GameFolder = gameFolder,
            GameFamily = GameSessionRules.GameFamily(running, gameProcess.ProcessId, gameProcess.StartTime, gameFolder),
            Catalog = catalogSource.Load(),
            AntivirusFolders = ReadAntivirusFolders(),
            NeverHoldBack = settings.NeverHoldBack
        };

        foreach (ProcessSnapshot process in running)
        {
            ProgramTracker tracker = TrackerOf(process);
            tracker.LastProcessorTime = process.ProcessorTime ?? TimeSpan.Zero;
            tracker.LastDiskBytes = process.DiskBytes ?? 0;
            if (settings.HoldBackPrograms && !GameSessionRules.IsProtected(process, protection) && GameSessionRules.IsListed(process, settings.AlwaysHoldBack))
                HoldBack(process, tracker, now);
        }

        lastSample = now;
        CloseListedApps(running);
        StopServices(now);
        store.Write(active);
        SessionStarted?.Invoke(this, active);
    }

    private void Sample(DateTimeOffset now)
    {
        if (active == null || protection == null)
            return;

        TimeSpan interval = now - lastSample;
        lastSample = now;
        IReadOnlyList<ProcessSnapshot> running = processes.List(true);
        protection.GameFamily.UnionWith(GameSessionRules.GameFamily(running, active.GameProcessId, active.GameStartTime, protection.GameFolder));

        foreach (ProcessSnapshot process in running)
        {
            if (GameSessionRules.IsProtected(process, protection))
                continue;

            bool isNew = !trackers.ContainsKey((process.ProcessId, process.StartTime));
            ProgramTracker tracker = TrackerOf(process);
            TimeSpan processorTime = process.ProcessorTime ?? tracker.LastProcessorTime;
            long diskBytes = process.DiskBytes ?? tracker.LastDiskBytes;
            // A program first seen now started during this interval, so all it used counts.
            TimeSpan processorUsed = isNew ? processorTime : processorTime - tracker.LastProcessorTime;
            long diskUsed = isNew ? diskBytes : diskBytes - tracker.LastDiskBytes;
            tracker.LastProcessorTime = processorTime;
            tracker.LastDiskBytes = diskBytes;
            if (processorUsed < TimeSpan.Zero)
                processorUsed = TimeSpan.Zero;
            if (diskUsed < 0)
                diskUsed = 0;
            tracker.TotalProcessor += processorUsed;
            tracker.TotalDisk += diskUsed;

            bool busy = GameSessionRules.IsBusy(processorUsed, diskUsed, interval);
            tracker.BusySamples = busy ? tracker.BusySamples + 1 : 0;

            if (!settings.HoldBackPrograms || tracker.IsSkipped)
                continue;

            bool always = GameSessionRules.IsListed(process, settings.AlwaysHoldBack);
            if (!tracker.IsHeldBack && (always || tracker.BusySamples >= GameSessionRules.SustainedSamples))
                HoldBack(process, tracker, now);

            if (tracker.IsHeldBack && !tracker.IsOnEfficiencyCores && busy && settings.UseEfficiencyCores && topology.EfficiencyCpuSets.Count > 0)
                MoveToEfficiencyCores(process, tracker, now);
        }

        active.Busiest = Busiest(now);
        store.Write(active);
    }

    private void HoldBack(ProcessSnapshot process, ProgramTracker tracker, DateTimeOffset now)
    {
        if (active == null)
            return;

        ProcessTuning? tuning = processes.ReadTuning(process.ProcessId, process.StartTime);
        // A program that asked for high priority did so deliberately, such as a recorder.
        if (tuning == null || tuning.IsCritical || tuning.PriorityClass == ProcessTuning.HighPriority || tuning.PriorityClass == ProcessTuning.RealtimePriority)
        {
            tracker.IsSkipped = true;
            return;
        }

        tracker.IsHeldBack = true;
        if (tuning.PriorityClass == ProcessTuning.NormalPriority || tuning.PriorityClass == ProcessTuning.AboveNormalPriority)
        {
            SessionChange priority = Change(SessionChangeKind.Priority, process, now, tuning);
            Record(priority);
            if (processes.SetPriority(process.ProcessId, process.StartTime, ProcessTuning.BelowNormalPriority))
                tracker.Changes.Add(SessionChangeKind.Priority);
            else
                Forget(priority);
        }

        SessionChange efficiency = Change(SessionChangeKind.EfficiencyMode, process, now, tuning);
        Record(efficiency);
        if (processes.SetThrottling(process.ProcessId, process.StartTime, ExecutionSpeedThrottling, ExecutionSpeedThrottling))
            tracker.Changes.Add(SessionChangeKind.EfficiencyMode);
        else
            Forget(efficiency);

        if (tracker.Changes.Count == 0)
        {
            tracker.IsHeldBack = false;
            tracker.IsSkipped = true;
        }
    }

    private void MoveToEfficiencyCores(ProcessSnapshot process, ProgramTracker tracker, DateTimeOffset now)
    {
        ProcessTuning? tuning = processes.ReadTuning(process.ProcessId, process.StartTime);
        tracker.IsOnEfficiencyCores = true;
        if (tuning == null)
            return;

        SessionChange cores = Change(SessionChangeKind.EfficiencyCores, process, now, tuning);
        Record(cores);
        if (processes.SetCpuSets(process.ProcessId, process.StartTime, topology.EfficiencyCpuSets))
            tracker.Changes.Add(SessionChangeKind.EfficiencyCores);
        else
            Forget(cores);
    }

    private void CloseListedApps(IReadOnlyList<ProcessSnapshot> running)
    {
        if (active == null || protection == null || settings.CloseApps.Count == 0)
            return;

        foreach (ProcessSnapshot process in running)
        {
            if (GameSessionRules.IsProtected(process, protection) || !GameSessionRules.IsListed(process, settings.CloseApps))
                continue;
            if (appCloser.AskToClose(process.ProcessId) && !active.ClosedApps.Contains(process.Name, StringComparer.OrdinalIgnoreCase))
                active.ClosedApps.Add(process.Name);
        }
    }

    private void StopServices(DateTimeOffset now)
    {
        if (active == null || protection == null || !settings.StopManualServices)
            return;

        HashSet<string> stoppable = new HashSet<string>(protection.Catalog.StoppableServices, StringComparer.OrdinalIgnoreCase);
        foreach (ServiceInfo service in serviceSource.ReadAll())
        {
            if (service.State != ServiceState.Running || service.StartType != ServiceStartType.Manual || !stoppable.Contains(service.Name))
                continue;

            SessionChange change = new SessionChange { Kind = SessionChangeKind.Service, ServiceName = service.Name, Name = service.DisplayName, ChangedAt = now };
            Record(change);
            try
            {
                serviceController.StopAsync(service.Name, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (InvalidOperationException)
            {
                Forget(change);
            }
            catch (UnauthorizedAccessException)
            {
                Forget(change);
            }
        }
    }

    private GameSessionSummary End(SessionEndReason reason)
    {
        ActiveSession ending = active!;
        DateTimeOffset endedAt = timeProvider.GetUtcNow();
        List<ProgramUsage> busiest = Busiest(endedAt);
        (int _, int alreadyClosed) = Restore(ending);
        DateTimeOffset restoredAt = timeProvider.GetUtcNow();

        GameSessionSummary summary = new GameSessionSummary
        {
            GameName = ending.GameName,
            GamePath = ending.GamePath,
            StartedAt = ending.StartedAt,
            EndedAt = endedAt,
            RestoredAt = restoredAt,
            HeldBack = HeldBackNames(ending),
            StoppedServices = ending.Changes.Where(c => c.Kind == SessionChangeKind.Service).Select(c => c.Name).ToList(),
            Busiest = busiest,
            AlreadyClosed = alreadyClosed,
            ClosedApps = ending.ClosedApps.ToList(),
            OnEfficiencyCores = ending.Changes.Where(c => c.Kind == SessionChangeKind.EfficiencyCores).Select(c => (c.ProcessId, c.StartTime)).Distinct().Count(),
            EndReason = reason
        };

        activity.Write(new ActivityRecord { Id = ending.Id, Kind = ActivityKind.GameSession, At = restoredAt, Session = summary, Path = ending.GamePath });
        store.Clear();
        active = null;
        protection = null;
        game = null;
        backgroundSince = null;
        trackers.Clear();
        SessionEnded?.Invoke(this, summary);
        return summary;
    }

    /// <summary>
    /// Puts every change back, newest first. Returns how many were put back and how many
    /// belonged to programs that have since closed.
    /// </summary>
    private (int Restored, int AlreadyClosed) Restore(ActiveSession session)
    {
        int restored = 0;
        HashSet<(int, long)> closed = [];
        for (int i = session.Changes.Count - 1; i >= 0; i--)
        {
            SessionChange change = session.Changes[i];
            if (change.Kind == SessionChangeKind.Service)
            {
                if (StartService(change.ServiceName))
                    restored++;
                continue;
            }

            bool done = change.Kind switch
            {
                SessionChangeKind.Priority => processes.SetPriority(change.ProcessId, change.StartTime, change.OriginalPriority),
                SessionChangeKind.EfficiencyMode => processes.SetThrottling(change.ProcessId, change.StartTime, change.OriginalThrottleControl, change.OriginalThrottleState),
                _ => processes.SetCpuSets(change.ProcessId, change.StartTime, change.OriginalCpuSets)
            };

            if (done)
                restored++;
            else if (!processes.IsRunning(change.ProcessId, change.StartTime))
                closed.Add((change.ProcessId, change.StartTime));
        }

        return (restored, closed.Count);
    }

    private bool StartService(string? serviceName)
    {
        if (string.IsNullOrEmpty(serviceName))
            return false;

        try
        {
            serviceController.StartAsync(serviceName, CancellationToken.None).GetAwaiter().GetResult();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void Record(SessionChange change)
    {
        active!.Changes.Add(change);
        store.Write(active);
    }

    private void Forget(SessionChange change)
    {
        active!.Changes.Remove(change);
        store.Write(active);
    }

    private ProgramTracker TrackerOf(ProcessSnapshot process)
    {
        (int, long) key = (process.ProcessId, process.StartTime);
        if (!trackers.TryGetValue(key, out ProgramTracker? tracker))
        {
            tracker = new ProgramTracker(process.Name, process.Path);
            trackers[key] = tracker;
        }

        return tracker;
    }

    private List<ProgramUsage> Busiest(DateTimeOffset now)
    {
        if (active == null || protection == null)
            return [];

        double seconds = Math.Max(1, (now - active.StartedAt).TotalSeconds) * Math.Max(1, processes.ProcessorCount);
        Dictionary<string, string> suggestions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ProgramSuggestion suggestion in protection.Catalog.Suggestions)
            suggestions.TryAdd(suggestion.Program, suggestion.Text);

        return trackers.Values
            .Where(t => t.TotalProcessor > TimeSpan.Zero || t.TotalDisk > 0)
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ProgramUsage
            {
                Name = g.Key,
                Path = g.First().Path,
                ProcessorSeconds = g.Sum(t => t.TotalProcessor.TotalSeconds),
                ProcessorShare = g.Sum(t => t.TotalProcessor.TotalSeconds) / seconds,
                DiskBytes = g.Sum(t => t.TotalDisk),
                WasHeldBack = g.Any(t => t.IsHeldBack),
                Changes = g.SelectMany(t => t.Changes).Distinct().ToList(),
                Suggestion = suggestions.TryGetValue(g.Key, out string? text) ? text : null
            })
            .OrderByDescending(u => u.ProcessorSeconds)
            .ThenByDescending(u => u.DiskBytes)
            .Take(GameSessionRules.SummaryCount)
            .ToList();
    }

    private IReadOnlyList<string> ReadAntivirusFolders()
    {
        try
        {
            return securityProducts.GetProductFolders();
        }
        catch (InvalidOperationException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }
    #endregion

    #region Static Methods
    private static SessionChange Change(SessionChangeKind kind, ProcessSnapshot process, DateTimeOffset now, ProcessTuning tuning)
    {
        return new SessionChange
        {
            Kind = kind,
            ProcessId = process.ProcessId,
            StartTime = process.StartTime,
            Name = process.Name,
            Path = process.Path,
            OriginalPriority = tuning.PriorityClass,
            OriginalThrottleControl = tuning.ThrottleControl,
            OriginalThrottleState = tuning.ThrottleState,
            OriginalCpuSets = tuning.CpuSets,
            ChangedAt = now
        };
    }

    private static List<string> HeldBackNames(ActiveSession session)
    {
        return session.Changes
            .Where(c => c.Kind != SessionChangeKind.Service)
            .Select(c => c.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
    #endregion

    private sealed class ProgramTracker
    {
        public ProgramTracker(string name, string? path)
        {
            Name = name;
            Path = path;
        }

        public string Name { get; }

        public string? Path { get; }

        public TimeSpan LastProcessorTime { get; set; }

        public long LastDiskBytes { get; set; }

        public TimeSpan TotalProcessor { get; set; }

        public long TotalDisk { get; set; }

        public int BusySamples { get; set; }

        public bool IsHeldBack { get; set; }

        public bool IsOnEfficiencyCores { get; set; }

        public bool IsSkipped { get; set; }

        public List<SessionChangeKind> Changes { get; } = [];
    }
}
