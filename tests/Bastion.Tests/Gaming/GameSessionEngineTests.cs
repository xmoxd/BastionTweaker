using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Windows.Gaming;
using Bastion.Windows.Health;
using Bastion.Windows.Settings;

namespace Bastion.Tests.Gaming;

/// <summary>
/// Game sessions against a fake machine: when they start, which programs they hold back and
/// when, what they never touch, and how everything is put back, including after a crash.
/// </summary>
public sealed class GameSessionEngineTests : IDisposable
{
    #region Constants
    private const int Game = 2000;
    private const int GameHelper = 2001;
    private const int AntiCheat = 2002;
    private const int Sync = 3000;
    private const int Notepad = 3001;
    private const int OtherSession = 3002;
    private const int Voice = 3003;
    private const int Recorder = 3004;
    private const int Scanner = 3005;
    private const int Chat = 3006;
    private const int Worker = 4000;
    private const string GameFolder = @"D:\SteamLibrary\steamapps\common\Adventure Works Racing";
    #endregion

    #region Fields
    private readonly string root = Path.Join(Path.GetTempPath(), "bastion-gaming-" + Guid.NewGuid().ToString("N"));
    private readonly FixedAppDataFolder appData;
    private readonly FakeGameProcessSystem processes = new FakeGameProcessSystem();
    private readonly FixedCpuTopology topology = new FixedCpuTopology();
    private readonly FixedGameLibrary library = new FixedGameLibrary();
    private readonly RecordingAppCloser closer = new RecordingAppCloser();
    private readonly FixedSecurityProducts security = new FixedSecurityProducts();
    private readonly FakeServiceHost services;
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 21, 4, 0, TimeSpan.Zero)) { ManualTimers = true };
    private readonly ActiveSessionStore store;
    private readonly ActivityJournal activity;
    private readonly SettingsStore settings;
    #endregion

    public GameSessionEngineTests()
    {
        appData = new FixedAppDataFolder(root);
        store = new ActiveSessionStore(appData, TestResets.SetAside());
        activity = new ActivityJournal(appData, TestResets.SetAside());
        settings = new SettingsStore(appData, TestResets.SetAside());
        services = new FakeServiceHost(
            new ServiceInfo { Name = "WSearch", DisplayName = "Windows Search", StartType = ServiceStartType.Manual, State = ServiceState.Running },
            new ServiceInfo { Name = "BITS", DisplayName = "Background Intelligent Transfer Service", StartType = ServiceStartType.Manual, State = ServiceState.Running });
        library.Games.Add(new RecognizedGame { Name = "Adventure Works Racing", Path = GameFolder, Source = "Steam" });
        security.Folders.Add(@"C:\Program Files\Fabrikam Antivirus");

        processes.Add(Game, GameFolder + @"\awr.exe");
        processes.Add(GameHelper, @"C:\Program Files\Common\crashreporter.exe", parent: Game);
        processes.Add(AntiCheat, @"C:\Program Files (x86)\EasyAntiCheat\EasyAntiCheat.exe");
        processes.Add(Sync, @"C:\Program Files\Contoso\sync.exe");
        processes.Add(Notepad, @"C:\Windows\notepad.exe");
        processes.Add(OtherSession, @"C:\Windows\System32\SearchIndexer.exe", session: 0);
        processes.Add(Voice, @"C:\Users\alex\AppData\Local\Wingtip\voice.exe");
        processes.Add(Recorder, @"C:\Program Files\Litware\recorder.exe", priority: ProcessTuning.HighPriority);
        processes.Add(Scanner, @"C:\Program Files\Fabrikam Antivirus\scanner.exe");
        processes.BeforeChange = AssertWrittenDown;
        Configure(new GameSessionSettings { Mode = GameSessionMode.On });
    }

    #region Public Methods
    [Fact]
    public void ASessionStartsOnlyWhenARecognisedGameCoversTheScreen()
    {
        GameSessionEngine engine = CreateEngine();

        engine.OnForeground(Window(Notepad, true));
        engine.OnForeground(Window(Game, false));
        Assert.False(engine.IsActive);

        engine.OnForeground(Window(Game, true));
        Assert.True(engine.IsActive);
        Assert.Equal("Adventure Works Racing", store.Read()?.GameName);
    }

    [Fact]
    public void SessionsDoNotStartWhenTurnedOff()
    {
        Configure(new GameSessionSettings { Mode = GameSessionMode.Off });
        GameSessionEngine engine = CreateEngine();

        engine.OnForeground(Window(Game, true));

        Assert.False(engine.IsActive);
    }

    [Fact]
    public void AProgramThatGetsBusyAfterTheGameStartedIsHeldBackOnceItStaysBusy()
    {
        GameSessionEngine engine = StartSession();
        FakeProcess worker = processes.Add(Worker, @"C:\Tools\BusyWorker.exe");

        Step(() => worker.ProcessorTime += TimeSpan.FromSeconds(5));
        engine.Tick();
        Assert.Equal(ProcessTuning.NormalPriority, worker.Priority);

        Step(() => worker.ProcessorTime += TimeSpan.FromSeconds(5));
        engine.Tick();

        Assert.Equal(ProcessTuning.BelowNormalPriority, worker.Priority);
        Assert.Equal((1u, 1u), (worker.ThrottleControl, worker.ThrottleState));
        Assert.Equal(ProcessTuning.NormalPriority, processes[Notepad].Priority);
        Assert.Contains(store.Read()!.Changes, c => c.ProcessId == Worker && c.Kind == SessionChangeKind.Priority && c.OriginalPriority == ProcessTuning.NormalPriority);
    }

    [Fact]
    public void AShortBurstIsLeftAlone()
    {
        GameSessionEngine engine = StartSession();
        FakeProcess sync = processes[Sync];

        Step(() => sync.ProcessorTime += TimeSpan.FromSeconds(5));
        engine.Tick();
        Step(() => sync.ProcessorTime += TimeSpan.FromMilliseconds(100));
        engine.Tick();
        Step(() => sync.ProcessorTime += TimeSpan.FromSeconds(5));
        engine.Tick();

        Assert.Equal(ProcessTuning.NormalPriority, sync.Priority);
    }

    [Fact]
    public void ADiskHeavyProgramIsHeldBackToo()
    {
        GameSessionEngine engine = StartSession();
        FakeProcess sync = processes[Sync];

        for (int i = 0; i < 2; i++)
        {
            Step(() => sync.DiskBytes += 100L * 1024 * 1024);
            engine.Tick();
        }

        Assert.Equal(ProcessTuning.BelowNormalPriority, sync.Priority);
    }

    [Fact]
    public void TheNeverTouchedRulesWinOverBothListsAndTheGameIsOnlyEverDescribed()
    {
        Configure(new GameSessionSettings { Mode = GameSessionMode.On, AlwaysHoldBack = ["EasyAntiCheat.exe", "crashreporter.exe", "SearchIndexer.exe", "scanner.exe", "voice.exe", "recorder.exe", GameFolder + @"\awr.exe"], NeverHoldBack = ["voice.exe"] });
        GameSessionEngine engine = StartSession();

        for (int i = 0; i < 3; i++)
        {
            Step(() =>
            {
                foreach (int id in new[] { Game, GameHelper, AntiCheat, OtherSession, Voice, Recorder, Scanner })
                    processes[id].ProcessorTime += TimeSpan.FromSeconds(5);
            });
            engine.Tick();
        }

        foreach (int id in new[] { Game, GameHelper, AntiCheat, OtherSession, Voice, Scanner })
            Assert.DoesNotContain(processes.Calls, call => !call.StartsWith("describe ", StringComparison.Ordinal) && call.Split(' ')[1] == id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.DoesNotContain(processes.Calls, call => call.StartsWith("priority " + Recorder, StringComparison.Ordinal) || call.StartsWith("throttle " + Recorder, StringComparison.Ordinal));
        Assert.Equal(ProcessTuning.HighPriority, processes[Recorder].Priority);
        Assert.Empty(store.Read()!.Changes);
    }

    [Fact]
    public void WhenTheGameClosesEverythingIsPutBackAndTheSessionGoesToHistory()
    {
        Configure(new GameSessionSettings { Mode = GameSessionMode.On, AlwaysHoldBack = ["notepad.exe"] });
        GameSessionEngine engine = StartSession();
        Assert.Equal(ProcessTuning.BelowNormalPriority, processes[Notepad].Priority);
        GameSessionSummary? ended = null;
        engine.SessionEnded += (sender, summary) => ended = summary;

        processes.Remove(Game);
        Step(() => { });
        engine.Tick();

        Assert.False(engine.IsActive);
        Assert.Equal(ProcessTuning.NormalPriority, processes[Notepad].Priority);
        Assert.Equal((0u, 0u), (processes[Notepad].ThrottleControl, processes[Notepad].ThrottleState));
        Assert.Null(store.Read());
        Assert.Equal(SessionEndReason.GameClosed, ended?.EndReason);
        ActivityRecord record = Assert.Single(activity.ReadAll());
        Assert.Equal(ActivityKind.GameSession, record.Kind);
        Assert.Equal(["notepad.exe"], record.Session?.HeldBack);
    }

    [Fact]
    public void AProgramWhoseIdWasReusedIsNotTouchedWhenPuttingBack()
    {
        Configure(new GameSessionSettings { Mode = GameSessionMode.On, AlwaysHoldBack = ["notepad.exe"] });
        GameSessionEngine engine = StartSession();
        processes.Remove(Notepad);
        FakeProcess reused = processes.Add(Notepad, @"C:\Windows\notepad.exe", startTime: 999_999);

        GameSessionSummary? summary = engine.Stop();

        Assert.Equal(ProcessTuning.NormalPriority, reused.Priority);
        Assert.Equal(1, summary?.AlreadyClosed);
    }

    [Fact]
    public void TheSessionEndsWhenTheGameStaysInTheBackgroundForTheSetTime()
    {
        Configure(new GameSessionSettings { Mode = GameSessionMode.On, RestoreAfterSeconds = 30 });
        GameSessionEngine engine = StartSession();

        engine.OnForeground(Window(Notepad, false));
        clock.Advance(TimeSpan.FromSeconds(20));
        engine.Tick();
        engine.OnForeground(Window(Game, true));
        clock.Advance(TimeSpan.FromSeconds(20));
        engine.Tick();
        Assert.True(engine.IsActive);

        engine.OnForeground(Window(Notepad, false));
        clock.Advance(TimeSpan.FromSeconds(31));
        engine.Tick();

        Assert.False(engine.IsActive);
        Assert.Equal(SessionEndReason.InBackground, activity.ReadAll().Single().Session?.EndReason);
    }

    [Fact]
    public void ACrashDuringASessionIsRepairedAtTheNextStart()
    {
        GameSessionEngine crashed = StartSession();
        FakeProcess worker = processes.Add(Worker, @"C:\Tools\BusyWorker.exe");
        for (int i = 0; i < 2; i++)
        {
            Step(() => worker.ProcessorTime += TimeSpan.FromSeconds(5));
            crashed.Tick();
        }
        Assert.Equal(ProcessTuning.BelowNormalPriority, worker.Priority);

        GameSessionEngine next = CreateEngine();
        int? restored = next.Repair();

        Assert.Equal(2, restored);
        Assert.Equal(ProcessTuning.NormalPriority, worker.Priority);
        Assert.Equal((0u, 0u), (worker.ThrottleControl, worker.ThrottleState));
        Assert.Null(store.Read());
        ActivityRecord record = Assert.Single(activity.ReadAll());
        Assert.Equal(ActivityKind.SessionRepaired, record.Kind);
        Assert.Null(CreateEngine().Repair());
    }

    [Fact]
    public void BusyHeldBackProgramsMoveToEfficiencyCoresOnlyOnAHybridProcessor()
    {
        topology.EfficiencyCpuSets = [264, 265, 266, 267];
        Configure(new GameSessionSettings { Mode = GameSessionMode.On, AlwaysHoldBack = ["notepad.exe"] });
        GameSessionEngine engine = StartSession();
        FakeProcess worker = processes.Add(Worker, @"C:\Tools\BusyWorker.exe");
        for (int i = 0; i < 2; i++)
        {
            Step(() => worker.ProcessorTime += TimeSpan.FromSeconds(5));
            engine.Tick();
        }

        Assert.Equal([264u, 265u, 266u, 267u], worker.CpuSets);
        Assert.Empty(processes[Notepad].CpuSets);

        GameSessionSummary? summary = engine.Stop();
        Assert.Empty(worker.CpuSets);
        Assert.Equal(1, summary?.OnEfficiencyCores);
    }

    [Fact]
    public void WithoutEfficiencyCoresNoCoresAreChanged()
    {
        GameSessionEngine engine = StartSession();
        FakeProcess worker = processes.Add(Worker, @"C:\Tools\BusyWorker.exe");
        for (int i = 0; i < 3; i++)
        {
            Step(() => worker.ProcessorTime += TimeSpan.FromSeconds(5));
            engine.Tick();
        }

        Assert.DoesNotContain(processes.Calls, call => call.StartsWith("cpusets", StringComparison.Ordinal));
    }

    [Fact]
    public void ServicesAreStoppedOnlyWhenTurnedOnAndOnlyThoseTheCatalogAllowsThenStartedAgain()
    {
        StartSession().Stop();
        Assert.Empty(services.Calls);

        Configure(new GameSessionSettings { Mode = GameSessionMode.On, StopManualServices = true });
        GameSessionEngine engine = StartSession();
        Assert.Equal(["WSearch stop"], services.Calls);

        GameSessionSummary? summary = engine.Stop();

        Assert.Equal(["WSearch stop", "WSearch start"], services.Calls);
        Assert.Equal(["Windows Search"], summary?.StoppedServices);
    }

    [Fact]
    public void AppsOnTheCloseListAreAskedToCloseAndNothingElse()
    {
        processes.Add(Chat, @"C:\Users\alex\AppData\Local\Contoso\chat.exe");
        Configure(new GameSessionSettings { Mode = GameSessionMode.On, CloseApps = ["chat.exe", "EasyAntiCheat.exe"] });

        GameSessionSummary? summary = StartSession().Stop();

        Assert.Equal([Chat], closer.Asked);
        Assert.Equal(["chat.exe"], summary?.ClosedApps);
    }

    [Fact]
    public void TheSummaryListsTheBusiestProgramsWithTheirShareAndASuggestion()
    {
        GameSessionEngine engine = StartSession();
        FakeProcess sync = processes[Sync];
        for (int i = 0; i < 4; i++)
        {
            Step(() =>
            {
                sync.ProcessorTime += TimeSpan.FromSeconds(4);
                processes[Notepad].ProcessorTime += TimeSpan.FromSeconds(1);
            });
            engine.Tick();
        }

        GameSessionSummary summary = engine.Stop()!;

        Assert.Equal(["sync.exe", "notepad.exe"], summary.Busiest.Select(u => u.Name));
        Assert.Equal("Pause syncing while you play.", summary.Busiest[0].Suggestion);
        Assert.True(summary.Busiest[0].WasHeldBack);
        Assert.Equal(16.0 / (20 * 8), summary.Busiest[0].ProcessorShare, 3);
    }

    [Fact]
    public void OutsideASessionNothingRunsOnATimerAndSamplingStopsWhenTheGameCloses()
    {
        FakeForegroundWatcher watcher = new FakeForegroundWatcher();
        using GameSessionHost host = new GameSessionHost(CreateEngine(), watcher, clock);

        Assert.True(host.StartSessions(false));
        Assert.True(watcher.IsWatching);
        Assert.Equal(0, clock.TimerCount);

        watcher.Show(Window(Notepad, true));
        Assert.Equal(0, clock.TimerCount);

        watcher.Show(Window(Game, true));
        Assert.True(host.Engine.IsActive);
        Assert.Equal(1, clock.TimerCount);

        processes.Remove(Game);
        clock.Advance(TimeSpan.FromSeconds(GameSessionRules.SampleSeconds));

        Assert.False(host.Engine.IsActive);
        Assert.Equal(0, clock.TimerCount);
        host.StopSessions();
        Assert.False(watcher.IsWatching);
    }

    [Fact]
    public void OnlyOneBastionProgramRunsGameSessionsAtATime()
    {
        using GameSessionHost first = new GameSessionHost(CreateEngine(), new FakeForegroundWatcher(), clock);
        using GameSessionHost second = new GameSessionHost(CreateEngine(), new FakeForegroundWatcher(), clock);
        Assert.True(first.StartSessions(false));

        Assert.False(RunOnOwnThread(() => second.StartSessions(false)));

        first.StopSessions();
        Assert.True(RunOnOwnThread(() =>
        {
            bool started = second.StartSessions(false);
            second.StopSessions();
            return started;
        }));
    }
    #endregion

    #region Private Methods
    private GameSessionEngine CreateEngine()
    {
        GameSessionEngine engine = new GameSessionEngine(library, processes, topology, store, services, services, closer, security, new FixedGamingCatalog(), activity, settings, clock);
        engine.Refresh();
        return engine;
    }

    private GameSessionEngine StartSession()
    {
        GameSessionEngine engine = CreateEngine();
        engine.OnForeground(Window(Game, true));
        Assert.True(engine.IsActive);
        return engine;
    }

    private void Configure(GameSessionSettings gaming)
    {
        settings.Save(settings.Load() with { Gaming = gaming });
    }

    private void Step(Action work)
    {
        work();
        clock.Advance(TimeSpan.FromSeconds(GameSessionRules.SampleSeconds));
    }

    private void AssertWrittenDown(string kind, int processId)
    {
        ActiveSession? session = store.Read();
        // Changes made while putting back need no record; those made during a session do.
        if (session == null)
            return;
        SessionChangeKind expected = kind switch
        {
            "priority" => SessionChangeKind.Priority,
            "throttle" => SessionChangeKind.EfficiencyMode,
            _ => SessionChangeKind.EfficiencyCores
        };
        Assert.Contains(session.Changes, c => c.ProcessId == processId && c.Kind == expected);
    }
    #endregion

    #region Static Methods
    private static bool RunOnOwnThread(Func<bool> work)
    {
        bool result = false;
        Thread thread = new Thread(() => result = work());
        thread.Start();
        thread.Join();
        return result;
    }

    private static ForegroundWindow Window(int processId, bool coversMonitor)
    {
        return new ForegroundWindow { Handle = processId, ProcessId = processId, CoversMonitor = coversMonitor };
    }
    #endregion

    #region Interface Implementations
    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }
    #endregion
}
