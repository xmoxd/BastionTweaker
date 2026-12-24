using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Enums;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Tests.Gaming;
using Bastion.Windows.Gaming;
using Bastion.Windows.Health;
using Bastion.Windows.Settings;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Gaming page's game session tab: every choice is saved at once and put back when it
/// cannot be, games and apps are added and removed, the program lists are kept only on
/// Done, and the live session and the last one are described.
/// </summary>
public sealed class GamingViewModelTests : IDisposable
{
    #region Constants
    private const int Game = 2000;
    private const int Sync = 3000;
    private const string GameFolder = @"D:\SteamLibrary\steamapps\common\Adventure Works Racing";
    private const string SyncPath = @"C:\Program Files\Contoso\Contoso Sync.exe";
    #endregion

    #region Fields
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly SettingsStore settings;
    private readonly ActivityJournal activity;
    private readonly FakeGameProcessSystem processes = new FakeGameProcessSystem();
    private readonly FixedCpuTopology topology = new FixedCpuTopology { EfficiencyCoreCount = 16, EfficiencyCpuSets = [0x110, 0x111] };
    private readonly FixedGameLibrary library = new FixedGameLibrary();
    private readonly FakeUnlockMachine install = new FakeUnlockMachine { Installed = true };
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly ScriptedFolderPicker picker = new ScriptedFolderPicker();
    private readonly RecordingNavigationService navigation = new RecordingNavigationService();
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 21, 4, 0, TimeSpan.Zero)) { ManualTimers = true };
    private readonly GameSessionEngine engine;
    private readonly EngineHost host;
    private readonly GameSessionModeManager manager;
    #endregion

    public GamingViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.Root);
        settings = new SettingsStore(appData, TestResets.SetAside());
        activity = new ActivityJournal(appData, TestResets.SetAside());
        FakeServiceHost services = new FakeServiceHost();
        library.Games.Add(new RecognizedGame { Name = "Adventure Works Racing", Path = GameFolder, Source = "Steam" });
        library.Games.Add(new RecognizedGame { Name = "Northwind Legends", Path = @"C:\XboxGames\Northwind Legends", Source = "Xbox" });
        processes.Add(Game, GameFolder + @"\awr.exe");
        processes.Add(Sync, SyncPath);
        engine = new GameSessionEngine(library, processes, topology, new ActiveSessionStore(appData, TestResets.SetAside()), services, services, new RecordingAppCloser(), new FixedSecurityProducts(), new FixedGamingCatalog(), activity, settings, clock);
        host = new EngineHost(engine);
        manager = new GameSessionModeManager(settings, new FakeAutoScanScheduler(), install, host);
        Configure(new GameSessionSettings { Mode = GameSessionMode.On, AlwaysHoldBack = [SyncPath, @"C:\Tools\other.exe"], NeverHoldBack = [@"C:\Tools\recorder.exe"] });
    }

    #region Public Methods
    [Fact]
    public void TheSavedChoicesGamesAndListsAreShown()
    {
        GamingViewModel gaming = Create();

        Assert.Equal(1, gaming.ModeIndex);
        Assert.Equal(1, gaming.RestoreIndex);
        Assert.Equal(["30 seconds", "2 minutes", "5 minutes", "10 minutes"], gaming.RestoreOptions);
        Assert.True(gaming.HoldBackPrograms);
        Assert.True(gaming.UseEfficiencyCores);
        Assert.False(gaming.StopManualServices);
        Assert.EndsWith("Always: 2 programs. Never: 1.", gaming.HoldBackDetail, StringComparison.Ordinal);
        Assert.Equal("This processor has 8 performance cores and 16 efficiency cores. Chosen programs that keep a core busy run on the efficiency cores only.", gaming.EfficiencyDetail);
        Assert.Equal(["Adventure Works Racing", "Northwind Legends"], gaming.Games.Select(game => game.Name));
        Assert.Equal("Steam · " + GameFolder, gaming.Games[0].Detail);
        Assert.StartsWith("Xbox app · ", gaming.Games[1].Detail, StringComparison.Ordinal);
        Assert.All(gaming.Games, game => Assert.True(game.IsFoundAutomatically));
        Assert.False(gaming.IsSessionActive);
        Assert.False(gaming.HasSummary);
        Assert.True(gaming.IsSessionView);
    }

    [Fact]
    public void EachChoiceIsSavedAtOnce()
    {
        GamingViewModel gaming = Create();

        gaming.RestoreIndex = 2;
        gaming.PauseScans = false;
        gaming.StopManualServices = true;
        gaming.ModeIndex = 0;

        GameSessionSettings saved = settings.Load().Gaming;
        Assert.Equal(300, saved.RestoreAfterSeconds);
        Assert.False(saved.PauseScans);
        Assert.True(saved.StopManualServices);
        Assert.Equal(GameSessionMode.Off, saved.Mode);
        Assert.Contains("stop", host.Calls);
        Assert.False(gaming.HasMessage);
    }

    [Fact]
    public void AutomaticWithoutTheInstalledCopyIsPutBackAndSaysWhy()
    {
        install.RunningInstalled = false;
        GamingViewModel gaming = Create();

        gaming.ModeIndex = 2;

        Assert.Equal(1, gaming.ModeIndex);
        Assert.Equal(GameSessionMode.On, settings.Load().Gaming.Mode);
        Assert.True(gaming.HasMessage);
        Assert.Equal("Automatic needs Bastion installed. Install it from Settings, then choose Automatic again.", gaming.MessageText);

        gaming.PauseScans = false;
        Assert.False(gaming.HasMessage);
    }

    [Fact]
    public void WithoutEfficiencyCoresThatActionIsOffAndSaysWhy()
    {
        topology.EfficiencyCoreCount = 0;
        topology.EfficiencyCpuSets = [];

        GamingViewModel gaming = Create();

        Assert.False(gaming.HasEfficiencyCores);
        Assert.False(gaming.UseEfficiencyCores);
        Assert.StartsWith("This processor has 8 cores of one kind", gaming.EfficiencyDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGameIAddIsRecognisedAndCanBeRemovedAgain()
    {
        GamingViewModel gaming = Create();
        picker.Programs.Enqueue(@"E:\Games\ASH Rally\ashrally.exe");

        await gaming.AddGameCommand.ExecuteAsync(null);

        Assert.Equal([@"E:\Games\ASH Rally\ashrally.exe"], settings.Load().Gaming.AddedGames);
        GameRowViewModel added = Assert.Single(gaming.Games, game => game.IsAddedByUser);
        Assert.Equal(@"Added by you · E:\Games\ASH Rally\ashrally.exe", added.Detail);
        Assert.Equal("start", host.Calls[^1]);

        added.RemoveCommand.Execute(null);

        Assert.Empty(settings.Load().Gaming.AddedGames);
        Assert.DoesNotContain(gaming.Games, game => game.IsAddedByUser);
    }

    [Fact]
    public async Task TheProgramListsAreKeptOnlyOnDoneAndAProgramIsOnOneListOnly()
    {
        GamingViewModel gaming = Create();
        dialogs.Answer = false;
        dialogs.OnProgramLists = async lists =>
        {
            picker.Programs.Enqueue(@"C:\Tools\recorder.exe");
            await lists.AddAlwaysCommand.ExecuteAsync(null);
        };

        await gaming.ChooseProgramsCommand.ExecuteAsync(null);

        Assert.Equal([@"C:\Tools\recorder.exe"], settings.Load().Gaming.NeverHoldBack);

        dialogs.Answer = true;
        await gaming.ChooseProgramsCommand.ExecuteAsync(null);

        ProgramListsViewModel shown = dialogs.ProgramLists[^1];
        Assert.True(shown.IsNeverEmpty);
        Assert.Equal(3, shown.Always.Count);
        Assert.Equal([SyncPath, @"C:\Tools\other.exe", @"C:\Tools\recorder.exe"], settings.Load().Gaming.AlwaysHoldBack);
        Assert.Empty(settings.Load().Gaming.NeverHoldBack);
        Assert.EndsWith("Always: 3 programs. Never: 0.", gaming.HoldBackDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAppIsAddedToTheCloseListOnlyAfterIAgree()
    {
        GamingViewModel gaming = Create();
        picker.Programs.Enqueue(@"C:\Program Files\Contoso\Contoso Chat.exe");
        dialogs.Answer = false;

        await gaming.AddCloseAppCommand.ExecuteAsync(null);

        Assert.Equal("Close Contoso Chat when a game starts?", Assert.Single(dialogs.Asked).Title);
        Assert.Empty(settings.Load().Gaming.CloseApps);
        Assert.False(gaming.HasCloseApps);

        picker.Programs.Enqueue(@"C:\Program Files\Contoso\Contoso Chat.exe");
        dialogs.Answer = true;
        await gaming.AddCloseAppCommand.ExecuteAsync(null);

        Assert.Equal(["Contoso Chat.exe"], settings.Load().Gaming.CloseApps);
        ProgramRowViewModel row = Assert.Single(gaming.CloseApps);
        Assert.Equal("Contoso Chat", row.Name);
        Assert.True(gaming.HasCloseApps);

        row.RemoveCommand.Execute(null);
        Assert.Empty(settings.Load().Gaming.CloseApps);
    }

    [Fact]
    public void TheLiveSessionIsDescribedAndEndingItShowsTheSummary()
    {
        // An earlier session, so the summary card is only hidden by the live one.
        activity.Write(new ActivityRecord { Id = "earlier", Kind = ActivityKind.GameSession, At = clock.GetUtcNow().AddDays(-1), Session = new GameSessionSummary { GameName = "Northwind Legends", GamePath = @"C:\XboxGames\Northwind Legends\nl.exe", StartedAt = clock.GetUtcNow().AddDays(-1).AddHours(-1), EndedAt = clock.GetUtcNow().AddDays(-1) } });
        GamingViewModel gaming = Create();
        Assert.True(gaming.ShowSummary);
        engine.Refresh();
        engine.OnForeground(new ForegroundWindow { Handle = 1, ProcessId = Game, CoversMonitor = true });

        host.RaiseChanged();

        Assert.True(gaming.IsSessionActive);
        Assert.False(gaming.IsSessionIdle);
        Assert.False(gaming.ShowSummary);
        Assert.Equal("Session active: Adventure Works Racing", gaming.ActiveTitle);
        Assert.StartsWith("Started at ", gaming.ActiveDetail, StringComparison.Ordinal);
        Assert.EndsWith("has been in the background for 2 minutes.", gaming.ActiveDetail, StringComparison.Ordinal);
        Assert.Equal("1 program", gaming.ActiveHeldBackText);
        Assert.Equal("0 programs", gaming.ActiveEfficiencyText);
        Assert.Equal("Paused", gaming.ActiveScansText);
        Assert.Equal("None, turned off", gaming.ActiveServicesText);

        clock.Advance(TimeSpan.FromMinutes(34));
        List<string?> raised = [];
        gaming.PropertyChanged += (sender, e) => raised.Add(e.PropertyName);
        gaming.EndSessionCommand.Execute(null);

        Assert.False(gaming.IsSessionActive);
        Assert.Contains(nameof(GamingViewModel.ShowSummary), raised);
        Assert.Contains(nameof(GamingViewModel.IsSessionIdle), raised);
        Assert.True(gaming.ShowSummary);
        Assert.Equal("Last session: Adventure Works Racing", gaming.SummaryTitle);
        Assert.Equal("1 program", gaming.SummaryHeldBackText);
        Assert.Equal(ProcessTuning.NormalPriority, processes[Sync].Priority);
    }

    [Fact]
    public void TheLastSessionShowsItsBusiestProgramsAndOpensHistory()
    {
        activity.Write(new ActivityRecord
        {
            Id = "s1",
            Kind = ActivityKind.GameSession,
            At = clock.GetUtcNow().AddHours(-1),
            Session = new GameSessionSummary
            {
                GameName = "Adventure Works Racing",
                GamePath = GameFolder + @"\awr.exe",
                StartedAt = clock.GetUtcNow().AddMinutes(-172),
                EndedAt = clock.GetUtcNow().AddHours(-1),
                HeldBack = Enumerable.Range(1, 14).Select(index => "program" + index + ".exe").ToList(),
                OnEfficiencyCores = 3,
                ClosedApps = ["Contoso Chat.exe"],
                Busiest =
                [
                    new ProgramUsage { Name = "Contoso Sync.exe", ProcessorShare = 0.062, DiskBytes = 1_503_238_554L, Suggestion = "Starts at sign-in." },
                    new ProgramUsage { Name = "Microsoft Teams.exe", ProcessorShare = 0.013, DiskBytes = 100_663_296L }
                ]
            }
        });

        GamingViewModel gaming = Create();

        Assert.True(gaming.ShowSummary);
        Assert.Contains("1 hour 52 minutes", gaming.SummaryDetail, StringComparison.Ordinal);
        Assert.Equal("14 programs", gaming.SummaryHeldBackText);
        Assert.Equal("3 programs", gaming.SummaryEfficiencyText);
        Assert.Equal("None", gaming.SummaryServicesText);
        Assert.Equal("Contoso Chat", gaming.SummaryAppsText);
        Assert.Equal(["Contoso Sync", "Microsoft Teams"], gaming.SummaryLines.Select(line => line.Name));
        Assert.Equal("6.2%", gaming.SummaryLines[0].ProcessorText);
        Assert.Equal("1.4 GB", gaming.SummaryLines[0].DiskText);
        Assert.Equal("No suggestion.", gaming.SummaryLines[1].Suggestion);

        gaming.OpenHistoryCommand.Execute(null);
        Assert.Equal(AppPage.History, navigation.CurrentPage);
    }

    [Fact]
    public void TheGraphicsTabIsChosenWithTheSelector()
    {
        GamingViewModel gaming = Create();

        gaming.ViewIndex = 1;

        Assert.False(gaming.IsSessionView);
        Assert.True(gaming.IsGraphicsView);
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Private Methods
    private GamingViewModel Create()
    {
        return new GamingViewModel(manager, library, topology, activity, dialogs, picker, navigation, new ResourceFileStrings(), clock);
    }

    private void Configure(GameSessionSettings gaming)
    {
        settings.Save(settings.Load() with { Gaming = gaming });
    }
    #endregion

    /// <summary>
    /// A host around a real engine that records what it was asked, without the session lock
    /// the real host shares with every other Bastion program.
    /// </summary>
    private sealed class EngineHost : IGameSessionHost
    {
        private readonly GameSessionEngine engine;

        public EngineHost(GameSessionEngine engine)
        {
            this.engine = engine;
        }

        public event EventHandler? Changed;

        public GameSessionEngine Engine
        {
            get
            {
                return engine;
            }
        }

        public bool IsRunning { get; private set; }

        public List<string> Calls { get; } = [];

        public bool StartSessions(bool wait)
        {
            Calls.Add("start");
            IsRunning = true;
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
            Calls.Add("refresh");
            engine.Refresh();
        }

        public void RaiseChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
