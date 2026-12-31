using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Right after a restart, while Windows is still starting its own services and the icon
/// cache, Bastion opens and every page is opened again and again, quickly, with the pages
/// that load program icons (Startup, Apps) in between. Bastion must still be running and
/// answering at the end. This keeps the hardening for the crash once seen on Startup in
/// every full run; the long hunt for that crash is the StartupSoak area.
/// </summary>
public static class StressSteps
{
    #region Constants
    public const string Area = "Stress";
    private const int Rounds = 5;
    private const int MaxPauseMilliseconds = 300;
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(12);
    #endregion

    #region Static Fields
    private static readonly string[] navigation = ["NavHome", "NavClean", "NavStartup", "NavServices", "NavApps", "NavTweaks", "NavGaming", "NavMemory", "NavHealth", "NavUnlock", "NavHistory", "NavVault", "NavSubscriptions", "SettingsItem"];
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return [new E2EStep("stress-after-restart", Area, "Right after a restart, every page opens again and again without Bastion closing", Run) { Break = StepBreak.Restart, Limit = Limit }];
    }

    private static Task Run(StepContext context)
    {
        context.Note($"opening Bastion {Environment.TickCount64 / 1000} s after Windows started");
        BastionApp app = context.StartApp();
        Random random = new Random(20261223);
        int opened = 0;

        for (int round = 0; round < Rounds && !app.HasExited; round++)
        {
            foreach (string page in navigation.OrderBy(_ => random.Next()))
            {
                app.Click(app.Find(page));
                opened++;
                Thread.Sleep(random.Next(MaxPauseMilliseconds));
                app.Click(app.Find(round % 2 == 0 ? "NavStartup" : "NavApps"));
                Thread.Sleep(random.Next(MaxPauseMilliseconds));
            }
        }

        context.Check(!app.HasExited, $"Bastion was gone after {opened} pages.{BastionApp.CrashReport()}");
        PublishedSteps.VisitEveryPage(context, app);
        context.Check(app.TryFind("StartupNotice") == null, "Bastion showed a notice that a part of it failed while the pages were opened.");
        context.Pass($"{opened} quick page changes, then every page opened with its title");
        context.CloseApp();
        return Task.CompletedTask;
    }
    #endregion
}
