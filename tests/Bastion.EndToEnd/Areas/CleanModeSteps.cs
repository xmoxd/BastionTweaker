using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Clean's Full and Custom modes against the junk the Clean steps seeded, plus three versions
/// in the NuGet global packages folder whose fate is known in advance:
/// - one no project refers to and unchanged for 120 days (Full deletes it),
/// - one as old that a project.assets.json refers to (kept),
/// - one no project refers to but changed today (kept).
/// Full also leaves the build output without restore files. Custom then takes exactly what is
/// ticked: one folder without restore files, ticked by hand with its warning shown, while the
/// safe build output is unticked and the git-tracked folder cannot be ticked at all.
/// They run after the Quick steps, in the Clean area.
/// </summary>
public static class CleanModeSteps
{
    #region Constants
    private const string Unused = "bastione2e.unused";
    private const string Used = "bastione2e.used";
    private const string Recent = "bastione2e.recent";
    private const string Version = "1.0.0";
    private const string Marker = "\u00a7";
    private static readonly TimeSpan OldAge = TimeSpan.FromDays(120);
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(20);
    #endregion

    #region Static Fields
    private static string? globalPackages;
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("clean-full", CleanSteps.Area, "Full also deletes NuGet versions unused for 90 days and leaves build output without restore files", CleanFull) { Limit = TimeSpan.FromMinutes(15) },
            new E2EStep("clean-custom", CleanSteps.Area, "Custom deletes exactly what is ticked, with a warning for build output Bastion could not confirm", CleanCustom) { Limit = TimeSpan.FromMinutes(15) },
        ];
    }

    /// <summary>
    /// Removes the package versions the Full step seeded; the Clean tidy step calls it.
    /// </summary>
    public static void Tidy()
    {
        if (globalPackages == null)
            return;

        foreach (string package in new[] { Unused, Used, Recent })
            Seed.Remove(Path.Join(globalPackages, package));
    }

    private static string VersionFolder(string package)
    {
        return Path.Join(globalPackages, package, Version);
    }

    private static void SeedPackage(string package, DateTime time)
    {
        string folder = VersionFolder(package);
        Seed.File(Path.Join(folder, "lib", "net10.0", package + ".dll"), 1, time);
        Seed.File(Path.Join(folder, package + ".nupkg"), 1, time);
        Seed.Age(Path.Join(folder, "lib", "net10.0"), time);
        Seed.Age(Path.Join(folder, "lib"), time);
        Seed.Age(folder, time);
        Seed.GiveToUser(Path.Join(globalPackages, package));
    }

    /// <summary>
    /// The build output with restore evidence the Quick clean took, back again so each mode
    /// has a safe group to take or leave.
    /// </summary>
    private static void SeedEvidenceProject(string assets)
    {
        Seed.Text(CleanSteps.Source(@"Evidence\App\App.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        Seed.File(CleanSteps.Source(@"Evidence\App\bin\Debug\App.dll"), 3);
        Seed.Text(CleanSteps.Source(@"Evidence\App\obj\project.assets.json"), assets);
        Seed.GiveToUser(CleanSteps.Source(@"Evidence\App"));
    }

    /// <summary>
    /// The start of a text from the resources, up to where its first value goes in.
    /// </summary>
    private static string Start(StepContext context, string key, int values)
    {
        object[] filled = Enumerable.Repeat<object>(Marker, values).ToArray();
        return context.Text(key, filled).Split(Marker)[0];
    }

    private static void ChooseMode(StepContext context, BastionApp app, string modeId)
    {
        context.Note($"choose {modeId}");
        app.ClickId(modeId);
        app.Settle();
    }

    private static AppDialog OpenConfirmation(StepContext context, BastionApp app)
    {
        context.Note("Clean now");
        app.ClickId("CleanNow");
        AppDialog dialog = app.WaitForDialog();
        context.Note($"the confirmation reads: {string.Join(" | ", dialog.Texts)}");
        return dialog;
    }

    private static void ExpectLine(StepContext context, AppDialog dialog, string text, bool shown)
    {
        context.Check(dialog.Shows(text) == shown, shown ? $"The confirmation does not list '{text}'." : $"The confirmation lists '{text}', which this mode should not take.");
        context.Pass(shown ? $"the confirmation lists '{text}'" : $"the confirmation does not list '{text}'");
    }

    private static void FinishClean(BastionApp app, AppDialog dialog)
    {
        dialog.Confirm();
        app.Find("CleanScanAgain", CleanSteps.CleanLimit);
        app.Settle();
    }

    private static Task CleanFull(StepContext context)
    {
        ShellResult locals = Shell.Run("cmd.exe", "/c", "dotnet", "nuget", "locals", "global-packages", "--list");

        if (locals.ExitCode != 0)
            context.Skip("This machine has no .NET SDK, so Bastion cannot ask where the NuGet global packages folder is; Full mode's package rule is checked on machines with the SDK.");

        globalPackages = locals.Output.Split(':', 2)[1].Trim();
        DateTime old = DateTime.UtcNow - OldAge;

        context.Note("three package versions: old and unused, old and used, recent and unused");
        SeedPackage(Unused, old);
        SeedPackage(Used, old);
        SeedPackage(Recent, DateTime.UtcNow);
        SeedEvidenceProject($"{{ \"version\": 3, \"libraries\": {{ \"BastionE2E.Used/{Version}\": {{ \"type\": \"package\" }} }} }}");

        CleanSteps.UseGit(context, true);
        BastionApp app = CleanSteps.Scan(context);
        string packages = context.Text("Clean_GroupNuGetPackages");
        CleanSteps.ExpectIn(context, app, CleanSteps.ReviewList, "Clean_GroupNuGetPackages", VersionFolder(Unused));
        CleanSteps.ExpectIn(context, app, CleanSteps.ReviewList, "Clean_GroupNuGetPackages", VersionFolder(Used));
        CleanSteps.ExpectIn(context, app, CleanSteps.ReviewList, "Clean_GroupNuGetPackages", VersionFolder(Recent));
        context.Note($"'{packages}' gives each version its reason");
        context.Check(app.HasText(context.Text("Clean_ReasonPackageUnused")), "No package version is shown as unused for 90 days.");
        context.Check(app.HasText(context.Text("Clean_ReasonPackageUsed")), "No package version is shown as used by a project.");
        context.Check(app.HasText(context.Text("Clean_ReasonPackageRecent")), "No package version is shown as changed in the last 90 days.");
        context.Pass("each package version has its reason");

        ChooseMode(context, app, "CleanModeFull");
        string leaves = context.Text("Clean_UnverifiedFull", Marker).Split(Marker)[1];
        context.Check(app.Texts().Any(text => text.Contains(leaves, StringComparison.Ordinal)) || app.HasText(context.Text("Clean_UnverifiedFull_One")), "Full does not say it leaves the build output without restore files.");
        context.Pass("Full says it leaves the build output without restore files");

        AppDialog dialog = OpenConfirmation(context, app);
        ExpectLine(context, dialog, Start(context, "Clean_ConfirmPackagesUnused", 1), true);
        ExpectLine(context, dialog, Start(context, "Clean_ConfirmUnverified", 1), false);
        FinishClean(app, dialog);

        context.Note("check the disk");
        CleanSteps.Gone(context, VersionFolder(Unused));
        CleanSteps.Kept(context, VersionFolder(Used));
        CleanSteps.Kept(context, VersionFolder(Recent));
        CleanSteps.Gone(context, CleanSteps.Source(@"Evidence\App\bin"));
        CleanSteps.Kept(context, CleanSteps.Source(@"NoEvidence\Lib\bin\Lib.dll"));
        CleanSteps.Kept(context, CleanSteps.Source(@"NoEvidence\Lib\obj\Lib.pdb"));
        CleanSteps.Kept(context, CleanSteps.Source(@"Tracked\Tool\bin\Tool.dll"));
        CleanSteps.Kept(context, CleanSteps.Temp("new.bin"));
        return Task.CompletedTask;
    }

    private static AutomationElement TickIn(BastionApp app, string listId, string tickId, string name)
    {
        return app.WaitFor(() => app.FindAllInside(listId, condition => condition.ByAutomationId(tickId)).FirstOrDefault(element => string.Equals(element.Properties.Name.ValueOrDefault, name, StringComparison.Ordinal)), PageWait, $"the tick '{name}' in {listId}");
    }

    private static void SetTick(StepContext context, BastionApp app, AutomationElement tick, bool on)
    {
        context.Check(tick.IsEnabled, $"{BastionApp.Describe(tick)} cannot be ticked.");
        app.BringIntoView(tick);

        if (tick.Patterns.Toggle.Pattern.ToggleState.Value != (on ? ToggleState.On : ToggleState.Off))
            app.Click(tick);

        app.WaitUntil(() => tick.Patterns.Toggle.Pattern.ToggleState.Value == (on ? ToggleState.On : ToggleState.Off), PageWait, $"{BastionApp.Describe(tick)} to be {(on ? "ticked" : "unticked")}");
        context.Pass($"{tick.Properties.Name.ValueOrDefault} {(on ? "ticked" : "unticked")}");
    }

    private static Task CleanCustom(StepContext context)
    {
        SeedEvidenceProject("{ \"version\": 3 }");
        CleanSteps.UseGit(context, true);
        BastionApp app = CleanSteps.Scan(context);
        ChooseMode(context, app, "CleanModeCustom");
        app.Find("CleanSelection", PageWait);

        context.Note("untick the safe build output");
        string buildOutput = context.Text("Clean_GroupBuildOutput");
        SetTick(context, app, TickIn(app, CleanSteps.SafeList, "CategoryGroupTick", buildOutput), false);

        context.Note("open the review build output and tick the folder without restore files");
        CleanSteps.ExpectIn(context, app, CleanSteps.ReviewList, "Clean_GroupBuildOutput", CleanSteps.Source(@"NoEvidence\Lib\bin"));
        context.Check(app.HasText(context.Text("Clean_ReasonUnverifiedItem")), "The folder without restore files does not say Bastion could not confirm it is build output.");
        SetTick(context, app, TickIn(app, CleanSteps.ReviewList, "FindingTick", @"Lib\bin"), true);
        // "{0} folders without restore files. ...; {1} ticked by you, {2}.": the text between
        // the folder count and the ticked count, then the 1.
        string ticked = context.Text("Clean_UnverifiedCustom", Marker, Marker, Marker).Split(Marker)[1] + "1";
        app.WaitUntil(() => app.Texts().Any(text => text.Contains(ticked, StringComparison.Ordinal)), PageWait, $"the warning to count the ticked folder ('{ticked}')");
        context.Pass($"the warning reads '{app.Texts().First(text => text.Contains(ticked, StringComparison.Ordinal))}'");

        context.Note("the git-tracked folder cannot be ticked");
        AutomationElement tracked = TickIn(app, CleanSteps.ReviewList, "FindingTick", @"Tool\bin");
        context.Check(!tracked.IsEnabled, "The git-tracked build output can be ticked.");
        context.Pass("the git-tracked build output cannot be ticked");

        AppDialog dialog = OpenConfirmation(context, app);
        ExpectLine(context, dialog, context.Text("Clean_ConfirmUnverified", context.Text("Clean_CountFolders_One")), true);
        ExpectLine(context, dialog, context.Text("Clean_ConfirmSkipUnticked", buildOutput), true);
        FinishClean(app, dialog);

        context.Note("check the disk");
        CleanSteps.Gone(context, CleanSteps.Source(@"NoEvidence\Lib\bin"));
        CleanSteps.Kept(context, CleanSteps.Source(@"NoEvidence\Lib\obj\Lib.pdb"));
        CleanSteps.Kept(context, CleanSteps.Source(@"Evidence\App\bin\Debug\App.dll"));
        CleanSteps.Kept(context, CleanSteps.Source(@"Evidence\App\obj\project.assets.json"));
        CleanSteps.Kept(context, CleanSteps.Source(@"Tracked\Tool\bin\Tool.dll"));
        context.CloseApp();
        return Task.CompletedTask;
    }
    #endregion
}
