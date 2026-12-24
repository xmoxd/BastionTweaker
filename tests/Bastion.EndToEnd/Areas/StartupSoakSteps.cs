using System.Globalization;
using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Hunts the crash once seen while the Startup page opened about a minute after a restart,
/// as a Windows notice dimmed the screen. Every round restarts the machine, opens Bastion at
/// a different moment inside the first two minutes, goes to Startup and, while its icons are
/// still loading, does one thing that disturbs the window: switches pages quickly, changes
/// the theme, changes the Windows accent colour, raises an administrator prompt or locks the
/// screen. A round fails when Bastion is gone afterwards; Windows keeps a full dump of each
/// crash (Initialize-E2EGuest.ps1) and the host reads it after the run (Read-CrashDumps.ps1).
/// It takes two to three hours, so it runs only when asked for by name: -Only StartupSoak.
/// </summary>
public static class StartupSoakSteps
{
    #region Constants
    public const string Area = "StartupSoak";
    private const int Rounds = 54;
    private const int EarliestSeconds = 15;
    private const int LatestSeconds = 105;
    private const int QuickSwitches = 14;
    private const int MaxSwitchPauseMilliseconds = 400;
    private const string CrashCountKey = "soak-crashes";
    private const string PromptCountKey = "soak-prompts";
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Afterwards = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PromptWait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PromptHeld = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan HostWait = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan RoundLimit = TimeSpan.FromMinutes(8);
    #endregion

    #region Static Fields
    private static readonly string[] otherPages = ["NavHome", "NavApps", "NavServices", "NavClean", "NavHealth", "NavTweaks"];
    private static readonly int[] accents = [0x0078D4, 0xE81123, 0x107C10, 0x8764B8, 0xFF8C00];
    private static readonly string[] disturbances = ["nothing else", "quick page switches", "theme changes", "accent colour changes", "an administrator prompt", "the lock screen"];
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        List<E2EStep> steps = [];

        for (int round = 0; round < Rounds; round++)
        {
            int number = round;
            steps.Add(new E2EStep($"soak-{round + 1:00}", Area, $"Round {round + 1}: Startup opens soon after a restart, with {disturbances[round % disturbances.Length]}", context => RunRound(context, number)) { Break = StepBreak.Restart, Limit = RoundLimit });
        }

        steps.Add(new E2EStep("soak-summary", Area, "No round ended with Bastion gone", Summarize));
        return steps;
    }

    private static Task RunRound(StepContext context, int round)
    {
        Random random = new Random(round * 7919 + 17);
        int target = random.Next(EarliestSeconds, LatestSeconds);
        WaitForUptime(context, target);
        context.Note($"opening Bastion {UptimeSeconds()} s after Windows started");

        BastionApp app = context.StartApp();

        try
        {
            app.Click(app.Find("NavStartup"));
            context.Note($"on Startup at {UptimeSeconds()} s");
            Disturb(context, app, round, random);
            Thread.Sleep(Afterwards);
            app.Click(app.Find("NavStartup"));
            app.Find("StartupSearch", PageWait);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && app.HasExited)
        {
            context.Log.Write($"driving the window failed after Bastion was gone: {exception.GetType().Name}: {exception.Message}");
        }

        if (app.HasExited)
        {
            int crashes = int.Parse(context.TryGet(CrashCountKey) ?? "0", CultureInfo.InvariantCulture) + 1;
            context.Set(CrashCountKey, crashes.ToString(CultureInfo.InvariantCulture));
            string code = "0x" + app.ExitCode.ToString("x8", CultureInfo.InvariantCulture);
            throw new StepFailedException($"Bastion was gone after the round, exit code {code}, {UptimeSeconds()} s after Windows started.{BastionApp.CrashReport()}");
        }

        context.Pass($"Startup open and answering at {UptimeSeconds()} s after Windows started");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static void Disturb(StepContext context, BastionApp app, int round, Random random)
    {
        switch (round % disturbances.Length)
        {
            case 0:
                Thread.Sleep(TimeSpan.FromSeconds(random.Next(2, 20)));
                break;
            case 1:
                for (int index = 0; index < QuickSwitches; index++)
                {
                    string page = index % 2 == 0 ? otherPages[random.Next(otherPages.Length)] : "NavStartup";
                    app.Click(app.Find(page));
                    Thread.Sleep(random.Next(MaxSwitchPauseMilliseconds));
                }

                break;
            case 2:
                foreach (string theme in new[] { "ThemeDark", "ThemeLight", "ThemeSystem" })
                {
                    app.Click(app.Find("SettingsItem"));
                    app.Click(app.Find(theme, PageWait));
                    app.Click(app.Find("NavStartup"));
                    Thread.Sleep(random.Next(MaxSwitchPauseMilliseconds));
                }

                break;
            case 3:
                for (int index = 0; index < accents.Length; index++)
                {
                    WindowsAccent.Set(accents[(index + round) % accents.Length]);
                    Thread.Sleep(random.Next(200, 1200));
                }

                break;
            case 4:
                RaisePrompt(context);
                break;
            default:
                LockScreen(context);
                break;
        }
    }

    private static void RaisePrompt(StepContext context)
    {
        ConsentPrompt.Raise(context.Paths.WorkPath("soak"));
        DateTime deadline = DateTime.UtcNow + PromptWait;

        while (!ConsentPrompt.IsShown() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(200);
        }

        if (!ConsentPrompt.IsShown())
        {
            context.Note("Windows showed no administrator prompt (it may be set not to ask); the screen was not dimmed");
            ConsentPrompt.Dismiss();
            return;
        }

        int prompts = int.Parse(context.TryGet(PromptCountKey) ?? "0", CultureInfo.InvariantCulture) + 1;
        context.Set(PromptCountKey, prompts.ToString(CultureInfo.InvariantCulture));
        context.Note($"administrator prompt shown at {UptimeSeconds()} s; ending it unanswered");
        Thread.Sleep(PromptHeld);

        if (!ConsentPrompt.Dismiss())
            context.AskHost("dismiss-consent", () => !ConsentPrompt.IsShown() && InputDesktop.IsDefault(), HostWait);
    }

    private static void LockScreen(StepContext context)
    {
        context.Note($"locking Windows at {UptimeSeconds()} s");
        SessionLock.Lock();
        context.Eventually(SessionLock.IsLocked, TimeSpan.FromSeconds(20), "Windows to lock");
        Thread.Sleep(TimeSpan.FromSeconds(3));
        context.AskHost("unlock", () => !SessionLock.IsLocked() && InputDesktop.IsDefault(), HostWait);
        Thread.Sleep(TimeSpan.FromSeconds(2));
    }

    private static Task Summarize(StepContext context)
    {
        int crashes = int.Parse(context.TryGet(CrashCountKey) ?? "0", CultureInfo.InvariantCulture);
        int prompts = int.Parse(context.TryGet(PromptCountKey) ?? "0", CultureInfo.InvariantCulture);
        context.Note($"{Rounds} rounds, {crashes} ended with Bastion gone, {prompts} administrator prompts shown");
        context.Check(crashes == 0, $"{crashes} of {Rounds} rounds ended with Bastion gone; see dumps.txt among the results.");
        context.Pass($"all {Rounds} rounds ended with Startup open; {prompts} administrator prompts were shown");
        return Task.CompletedTask;
    }

    private static void WaitForUptime(StepContext context, int seconds)
    {
        long waited = seconds - UptimeSeconds();

        if (waited > 0)
        {
            context.Note($"waiting until {seconds} s after Windows started");
            Thread.Sleep(TimeSpan.FromSeconds(waited));
        }
    }

    private static long UptimeSeconds()
    {
        return Environment.TickCount64 / 1000;
    }
    #endregion
}
