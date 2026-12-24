using System.Diagnostics;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Game sessions with a real full-screen program: a copy of the runner in its own folder,
/// added as a game, covers the monitor; a busy program the runner starts after it is held
/// back (lower priority and efficiency mode, and efficiency cores where the processor has
/// them) and put back when the game closes. Ending Bastion in the middle of a session leaves
/// the changes, and the next start repairs them and says so in History. The game itself is
/// never changed.
/// </summary>
public static class GamingSteps
{
    #region Constants
    public const string Area = "Gaming";
    private const string GameFolderName = @"Games\E2E Rally";
    private const string GameExeName = "E2ERally.exe";
    private const string GameName = "E2ERally";
    private const string GameTitle = "Bastion E2E Rally";
    private const string HeldKey = "gaming.busy";
    private const int GameSessionSampleSeconds = 5;
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SessionWait = TimeSpan.FromSeconds(30);
    // Two five-second samples make a program busy; the rest is slack for a slow guest.
    private static readonly TimeSpan HoldWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RestoreWait = TimeSpan.FromSeconds(30);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("gaming-setup", Area, "Game session On, with a test game added through Add a game", Setup),
            new E2EStep("gaming-session", Area, "A program that gets busy during a session is held back, and put back when the game closes", Session) { Limit = TimeSpan.FromMinutes(8) },
            new E2EStep("gaming-repair", Area, "Ending Bastion mid-session leaves the changes; the next start repairs them and History says so", Repair) { Limit = TimeSpan.FromMinutes(8) },
            new E2EStep("gaming-cleanup", Area, "Game session Off and the test game removed", Cleanup),
        ];
    }

    /// <summary>
    /// For the setup steps: turns game sessions and holding back on and adds the test game,
    /// in whichever copy of Bastion is open.
    /// </summary>
    public static void AddTestGame(StepContext context, BastionApp app)
    {
        CopyGame(context);
        app.Navigate("NavGaming");
        app.Find("GamingAddGame", PageWait);
        app.Click(app.Find("GamingModeOn"));
        app.Settle();

        AutomationElement holdBack = app.Find("GamingHoldBack");
        app.BringIntoView(holdBack);
        app.SetToggle(holdBack, true);

        if (!app.HasText(GameName))
        {
            app.ClickId("GamingAddGame");
            FilePicker.Choose(app, GameExe(context));
            app.FindText(GameName, PageWait);
        }

        context.Pass("game sessions are on, with the test game added");
    }

    /// <summary>
    /// Starts the test game in front and a busy program after it, and waits until Bastion
    /// holds the busy program back: the open app in On mode, its background program in
    /// Automatic mode. The caller ends both with <see cref="EndSession"/>.
    /// </summary>
    public static (Process Game, Process Busy) StartHeldSession(StepContext context, BastionApp app, bool appRunsSession = true)
    {
        app.Navigate("NavGaming");
        app.Find("GamingAddGame", PageWait);
        Process game = StartGame(context, app);

        if (appRunsSession)
            context.Eventually(() => app.TryFind("GamingEndSession") != null, SessionWait, "Bastion to show the session as active");
        Process busy = StartBusy(context);
        int busyId = busy.Id;
        context.Eventually(() => IsHeld(busyId), HoldWait, "the busy program to be held back");
        context.Pass($"a game session is active and holds the busy program ({busyId}) back");
        return (game, busy);
    }

    public static bool IsHeld(int processId)
    {
        return ProcessProbe.Priority(processId) == ProcessPriorityClass.BelowNormal && ProcessProbe.IsThrottled(processId);
    }

    public static void ExpectPutBack(StepContext context, int busyId)
    {
        context.Eventually(() => ProcessProbe.Priority(busyId) == ProcessPriorityClass.Normal && !ProcessProbe.IsThrottled(busyId) && ProcessProbe.CpuSets(busyId).Count == 0, RestoreWait, "the busy program to be put back: normal priority, no efficiency mode, no processor sets");
        context.Pass("the busy program is put back");
    }

    public static void EndSession((Process Game, Process Busy) session)
    {
        Fixtures.Stop(session.Busy);
        StopGame(session.Game);
        session.Game.Dispose();
    }

    /// <summary>
    /// For the setup steps: removes the test game and turns game sessions off again.
    /// </summary>
    public static void RemoveTestGame(StepContext context, BastionApp app)
    {
        app.Navigate("NavGaming");
        app.Find("GamingAddGame", PageWait);
        AutomationElement? remove = app.TryFind("GamingRemoveGame");

        if (remove != null)
        {
            app.BringIntoView(remove);
            app.Click(remove);
            app.Settle();
        }

        app.Click(app.Find("GamingModeOff"));
        app.Settle();
        string folder = context.Paths.WorkPath(GameFolderName);

        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }

    private static string GameExe(StepContext context)
    {
        return Path.Join(context.Paths.WorkPath(GameFolderName), GameExeName);
    }

    /// <summary>
    /// The test game is a copy of the runner in a folder of its own, so its path is not the
    /// runner's: the busy program the runner starts is then another program, not the game.
    /// </summary>
    private static void CopyGame(StepContext context)
    {
        string folder = context.Paths.WorkPath(GameFolderName);
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);

        foreach (string file in Directory.EnumerateFiles(context.Paths.Runner, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(context.Paths.Runner, file);
            if (relative.StartsWith("Spec", StringComparison.OrdinalIgnoreCase))
                continue;

            string target = Path.Join(folder, string.Equals(relative, Path.GetFileName(context.Paths.RunnerExe), StringComparison.OrdinalIgnoreCase) ? GameExeName : relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
    }

    private static BastionApp OpenGaming(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavGaming");
        app.Find("GamingAddGame", PageWait);
        return app;
    }

    private static Task Setup(StepContext context)
    {
        CopyGame(context);
        BastionApp app = OpenGaming(context);
        app.Click(app.Find("GamingModeOn"));
        app.Settle();

        AutomationElement holdBack = app.Find("GamingHoldBack");
        app.BringIntoView(holdBack);
        app.SetToggle(holdBack, true);

        app.ClickId("GamingAddGame");
        FilePicker.Choose(app, GameExe(context));
        // A row is a Grid, which UI Automation does not show; its name text stands for it.
        app.FindText(GameName, PageWait);
        context.Pass("The test game is listed as a game the person added");
        return Task.CompletedTask;
    }

    private static Task Session(StepContext context)
    {
        BastionApp app = OpenGaming(context);
        using Process game = StartGame(context, app);
        int gameId = game.Id;
        Process? busy = null;

        try
        {
            context.Eventually(() => app.TryFind("GamingEndSession") != null, SessionWait, "Bastion to show the session as active");
            context.Pass("A session started when the test game covered the monitor");

            // Started after the game, as a build that begins mid-game would be.
            busy = StartBusy(context);
            int busyId = busy.Id;
            context.Equal(ProcessPriorityClass.Normal, ProcessProbe.Priority(busyId), "the busy program's priority before Bastion sees it");
            context.Check(!ProcessProbe.IsThrottled(busyId), "The busy program runs without efficiency mode at first.");

            context.Eventually(() => ProcessProbe.Priority(busyId) == ProcessPriorityClass.BelowNormal && ProcessProbe.IsThrottled(busyId), HoldWait, "the busy program to be held back: below normal priority and efficiency mode");
            context.Pass("The program that got busy after the game started was held back");
            CheckCores(context, busyId);
            CheckGameUntouched(context, gameId);

            game.Kill();
            game.WaitForExit(10000);
            context.Eventually(() => ProcessProbe.Priority(busyId) == ProcessPriorityClass.Normal && !ProcessProbe.IsThrottled(busyId) && ProcessProbe.CpuSets(busyId).Count == 0, RestoreWait, "the busy program to be put back when the game closed");
            context.Pass("Everything was put back when the game closed");

            context.Eventually(() => app.TryFind("GamingOpenHistory") != null, RestoreWait, "the session summary to appear");
            app.ClickId("GamingOpenHistory");
            app.FindText(context.Text("History_GameSession", GameName), PageWait);
            context.Pass("The session is in History");
        }
        finally
        {
            Fixtures.Stop(busy);
            StopGame(game);
        }

        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task Repair(StepContext context)
    {
        BastionApp app = OpenGaming(context);
        using Process game = StartGame(context, app);
        Process? busy = null;

        try
        {
            context.Eventually(() => app.TryFind("GamingEndSession") != null, SessionWait, "Bastion to show the session as active");
            busy = StartBusy(context);
            int busyId = busy.Id;
            context.Set(HeldKey, busyId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            context.Eventually(() => ProcessProbe.Priority(busyId) == ProcessPriorityClass.BelowNormal && ProcessProbe.IsThrottled(busyId), HoldWait, "the busy program to be held back");

            context.Note("Ending Bastion in the middle of the session");
            using (Process bastion = Process.GetProcessById(app.ProcessId))
            {
                bastion.Kill();
                bastion.WaitForExit(15000);
            }

            context.CloseApp();
            Thread.Sleep(TimeSpan.FromSeconds(GameSessionSampleSeconds * 2));
            context.Equal(ProcessPriorityClass.BelowNormal, ProcessProbe.Priority(busyId), "the busy program's priority after Bastion ended");
            context.Check(ProcessProbe.IsThrottled(busyId), "The busy program stays in efficiency mode after Bastion ended: nothing put it back yet.");

            game.Kill();
            game.WaitForExit(10000);

            BastionApp again = context.StartApp();
            context.Eventually(() => ProcessProbe.Priority(busyId) == ProcessPriorityClass.Normal && !ProcessProbe.IsThrottled(busyId) && ProcessProbe.CpuSets(busyId).Count == 0, RestoreWait, "the next start to put the busy program back");
            context.Pass("The next start repaired the interrupted session");

            again.Navigate("NavHistory");
            again.FindText(context.Text("History_SessionRepaired"), PageWait);
            context.Pass("History says the session was repaired");
        }
        finally
        {
            Fixtures.Stop(busy);
            StopGame(game);
        }

        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task Cleanup(StepContext context)
    {
        BastionApp app = OpenGaming(context);
        // Only a game the person added has Remove, and the test game is the only one.
        AutomationElement? remove = app.TryFind("GamingRemoveGame");
        if (remove != null)
        {
            app.BringIntoView(remove);
            app.Click(remove);
            app.Settle();
        }

        app.Click(app.Find("GamingModeOff"));
        app.Settle();
        context.Check(app.TryFind("GamingRemoveGame") == null && !app.HasText(GameName), "The test game is no longer listed.");
        context.CloseApp();

        string folder = context.Paths.WorkPath(GameFolderName);
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Starts the test game and brings its window to the front, as clicking it would, then
    /// waits until it really is the foreground window.
    /// </summary>
    private static Process StartGame(StepContext context, BastionApp app)
    {
        ProcessStartInfo start = new ProcessStartInfo(GameExe(context), Fixtures.Arguments("game", "--title", GameTitle)) { UseShellExecute = false };
        Process game = Process.Start(start) ?? throw new StepFailedException("The test game did not start.");
        game.PriorityClass = ProcessPriorityClass.Normal;
        context.Eventually(() => { game.Refresh(); return game.MainWindowHandle != IntPtr.Zero; }, SessionWait, "the test game's window");
        app.Automation.FromHandle(game.MainWindowHandle).AsWindow().SetForeground();
        context.Eventually(() => ForegroundProcessId() == game.Id, SessionWait, "the test game to be the foreground window");
        return game;
    }

    /// <summary>
    /// Starts the busy program at normal priority. The runner is a scheduled task, which
    /// Windows runs below normal, and a program it starts would otherwise inherit that.
    /// </summary>
    private static Process StartBusy(StepContext context)
    {
        Process busy = Fixtures.Start(context.Paths, "busy", "--file", context.Paths.WorkPath(@"Gaming\busy.bin"));
        busy.PriorityClass = ProcessPriorityClass.Normal;
        return busy;
    }

    /// <summary>
    /// Closes the test game, as a person quitting it; safe to call again.
    /// </summary>
    public static void StopGame(Process game)
    {
        try
        {
            if (!game.HasExited)
            {
                game.Kill();
                game.WaitForExit(10000);
            }
        }
        catch (InvalidOperationException)
        {
            // It had already ended.
        }
    }

    private static int ForegroundProcessId()
    {
        IntPtr window = NativeMethods.GetForegroundWindow();
        uint thread = NativeMethods.GetWindowThreadProcessId(window, out uint processId);
        return thread == 0 ? 0 : (int)processId;
    }

    /// <summary>
    /// On a processor with efficiency cores the busy program is kept on them; a guest whose
    /// virtual processors are all of one kind has none, and nothing may be set.
    /// </summary>
    private static void CheckCores(StepContext context, int busyId)
    {
        IReadOnlyList<uint> efficiency = ProcessProbe.EfficiencyCpuSets();
        if (efficiency.Count == 0)
        {
            context.Equal(0, ProcessProbe.CpuSets(busyId).Count, "processor sets set on the busy program on a PC with one kind of core");
            context.Finding("This guest's processors are all of one kind, so keeping programs on efficiency cores could not be shown here; ordinary tests cover it.");
            return;
        }

        context.Eventually(() => ProcessProbe.CpuSets(busyId).Count > 0, HoldWait, "the busy program to be kept on efficiency cores");
        context.Check(ProcessProbe.CpuSets(busyId).All(efficiency.Contains), "The busy program is kept on efficiency cores only.");
    }

    private static void CheckGameUntouched(StepContext context, int gameId)
    {
        context.Equal(ProcessPriorityClass.Normal, ProcessProbe.Priority(gameId), "the game's priority");
        context.Check(!ProcessProbe.IsThrottled(gameId), "The game runs without efficiency mode.");
        context.Equal(0, ProcessProbe.CpuSets(gameId).Count, "processor sets on the game");
        context.Pass("The game itself was not changed");
    }
    #endregion
}
