using System.Diagnostics;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Clean, with junk whose fate is known in advance:
/// - a project with restore evidence (safe: its bin and obj go),
/// - a project without evidence (review: both stay),
/// - a real git repository that tracks a bin folder (review: it stays; its obj goes),
/// - old and new temporary files (the old go, the new stay), an old folder holding a
///   junction to a folder outside (the folder goes, what the junction points at stays),
/// - an old temporary file another program holds open (skipped as in use),
/// - a file in a protected folder (never touched),
/// - a NuGet HTTP cache entry, when the machine has the .NET SDK.
/// Git is the copy the run brings along, put on PATH for Bastion; a last step takes it off
/// PATH and checks what Bastion does without git.
/// Full and Custom follow, in <see cref="CleanModeSteps"/>, before the tidy step.
/// </summary>
public static class CleanSteps
{
    #region Constants
    public const string Area = "Clean";
    internal const string SafeList = "CleanSafeGroups";
    private const int MaxRowsShown = 12;
    internal const string ReviewList = "CleanReviewGroups";
    private const string SkippedList = "CleanSkippedGroups";
    private const string Prefix = "BastionE2E-";
    // "Show all 12 folders", "Show all 8 items" and "Show more" all start with it.
    internal const string ShowButtonStart = "Show ";
    private static readonly TimeSpan OldAge = TimeSpan.FromDays(3);
    private static readonly TimeSpan ScanLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(20);
    internal static readonly TimeSpan CleanLimit = TimeSpan.FromMinutes(10);
    private const int GroupReads = 3;
    #endregion

    #region Static Fields
    private static Process? holder;
    private static string? pathWithoutGit;
    #endregion

    #region Static Methods
    /// <summary>
    /// Scans as a person would: Scan on a page that has not scanned yet, Scan again beside
    /// Clean now when earlier results are still shown. It waits for the new results, not the
    /// ones already on the page.
    /// </summary>
    public static void ScanNow(StepContext context, BastionApp app)
    {
        context.Note("scan");
        app.WaitUntil(() => app.TryFind("CleanScan") != null || app.TryFind("CleanRescan") != null, PageWait, "Scan or Scan again");
        bool hadResults = app.TryFind("CleanScan") == null;
        app.ClickId(hadResults ? "CleanRescan" : "CleanScan");

        if (hadResults)
            app.WaitUntil(() => app.TryFind("CleanNow") == null, PageWait, "the earlier results to make way for the new scan");

        app.Find("CleanNow", ScanLimit);
        app.Settle();
    }

    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("clean-seed", Area, "Seeds build output, temporary files, a link and a protected file", SeedJunk),
            new E2EStep("clean-scan", Area, "Scan puts every item in the right group", ScanAndCheckGroups) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("clean-now", Area, "Clean now removes exactly the safe items and groups what it skipped", CleanNowAndCheckDisk) { Limit = TimeSpan.FromMinutes(15) },
            new E2EStep("clean-nuget", Area, "A NuGet HTTP cache entry is cleaned", CleanNuGetCache) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("clean-no-git", Area, "Without git, the evidence rule alone decides", ScanWithoutGit) { Limit = TimeSpan.FromMinutes(10) },
            .. CleanModeSteps.Create(),
            new E2EStep("clean-tidy", Area, "Removes what the Clean steps left", Tidy),
        ];
    }

    internal static string Source(string relative)
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "source", "BastionE2E", relative);
    }

    internal static string Temp(string name)
    {
        return Path.Join(Path.GetTempPath(), Prefix + name);
    }

    private static string Outside(StepContext context)
    {
        return context.Paths.WorkPath(@"outside\keep.txt");
    }

    private static string ProtectedFile()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Package Cache", "BastionE2E", "keep.bin");
    }

    private static string Git(StepContext context)
    {
        return Path.Join(context.Paths.Git, "cmd", "git.exe");
    }

    /// <summary>
    /// Bastion finds git on PATH. The machine's own PATH has no git; the run's copy is put
    /// in front for the steps that want it.
    /// </summary>
    internal static void UseGit(StepContext context, bool withGit)
    {
        pathWithoutGit ??= string.Join(Path.PathSeparator, (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator).Where(entry => entry.Length > 0 && !File.Exists(Path.Join(entry, "git.exe"))));
        string path = withGit ? $"{Path.GetDirectoryName(Git(context))}{Path.PathSeparator}{pathWithoutGit}" : pathWithoutGit;
        Environment.SetEnvironmentVariable("PATH", path);
        context.Note(withGit ? "git is on PATH for Bastion" : "git is not on PATH");
    }

    private static Task SeedJunk(StepContext context)
    {
        DateTime old = DateTime.UtcNow - OldAge;
        Seed.Remove(Source(string.Empty));

        context.Note("a project with restore evidence");
        Seed.Text(Source(@"Evidence\App\App.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        Seed.File(Source(@"Evidence\App\bin\Debug\App.dll"), 24);
        Seed.Text(Source(@"Evidence\App\obj\project.assets.json"), "{ \"version\": 3 }");
        Seed.File(Source(@"Evidence\App\obj\Debug\App.pdb"), 2);

        context.Note("a project without restore evidence");
        Seed.Text(Source(@"NoEvidence\Lib\Lib.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        Seed.File(Source(@"NoEvidence\Lib\bin\Lib.dll"), 22);
        Seed.File(Source(@"NoEvidence\Lib\obj\Lib.pdb"), 2);

        context.Note("a git repository that tracks its bin folder");
        Seed.Text(Source(@"Tracked\Tool\Tool.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        Seed.File(Source(@"Tracked\Tool\bin\Tool.dll"), 20);
        Seed.Text(Source(@"Tracked\Tool\obj\project.assets.json"), "{ \"version\": 3 }");
        Seed.File(Source(@"Tracked\Tool\obj\Debug\Tool.pdb"), 2);
        string repository = Source("Tracked");
        Shell.Require(Git(context), "-C", repository, "init", "-q");
        Shell.Require(Git(context), "-C", repository, "add", "-f", "Tool/Tool.csproj", "Tool/bin/Tool.dll");
        Shell.Require(Git(context), "-C", repository, "-c", "user.name=Bastion tests", "-c", "user.email=tests@example.invalid", "commit", "-q", "-m", "Tracked build output");
        string tracked = Shell.Require(Git(context), "-C", repository, "ls-files").Trim();
        context.Check(tracked.Contains("Tool/bin/Tool.dll", StringComparison.Ordinal), $"git does not track the bin file: {tracked}");
        Seed.GiveToUser(Source(string.Empty));

        context.Note("temporary files, old and new");
        Seed.File(Temp("old.bin"), 30, old);
        Seed.File(Temp("new.bin"), 31);
        Seed.File(Temp("old-folder\\data.bin"), 26, old);
        Seed.Text(Outside(context), "outside the temporary folder");
        Seed.Junction(Temp("old-folder\\link"), Path.GetDirectoryName(Outside(context))!);
        // Bastion keeps young entries in a temporary folder, links included, so the link is
        // aged too; aging it must not reach through to the folder it points to.
        Seed.AgeLink(Temp("old-folder\\link"), old);
        Seed.Age(Temp("old-folder"), old);
        Seed.File(Temp("held.bin"), 28, old);

        context.Note("a file in a protected folder");
        Seed.File(ProtectedFile(), 1);

        context.Note("a program holds an old temporary file open");
        holder = Fixtures.Hold(context.Paths, Temp("held.bin"));
        context.Pass("junk seeded");
        return Task.CompletedTask;
    }

    internal static BastionApp Scan(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavClean");
        ScanNow(context, app);
        return app;
    }

    internal static void ExpectIn(StepContext context, BastionApp app, string list, string groupKey, string path)
    {
        string group = context.Text(groupKey);
        IReadOnlyList<string> rows = [];
        bool shown = false;

        // A long group can still be laying out after "Show all" is pressed in another group,
        // and one read can miss rows; the group is read again before the step fails.
        for (int read = 0; read < GroupReads && !shown; read++)
        {
            if (read > 0)
                app.Settle();

            rows = CategoryGroups.Rows(app, list, group, ShowButtonStart);
            shown = rows.Any(text => string.Equals(text.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
        }

        // Read where the page is, a row of a long group can still be missed; the list is then
        // read group by group from its top, the way that has always found every row.
        if (!shown && CategoryGroups.GroupsShowing(app, list, ShowButtonStart, path).Contains(group, StringComparer.Ordinal))
        {
            shown = true;
            context.Note($"{Path.GetFileName(path)} found when {list} was read group by group from its top");
        }

        if (!shown)
        {
            string found = string.Join(", ", CategoryGroups.GroupNames(app, list));
            string showing = string.Join(", ", AllGroupsShowing(context, app, path));
            context.Check(false, $"{path} is not in '{group}' of {list}. The list {(app.TryFind(list) == null ? "was not found" : $"has the groups [{found}]")}; '{group}' shows [{string.Join(" | ", rows.Take(MaxRowsShown))}]. Groups showing it: [{showing}].");
        }
        context.Pass($"{Path.GetFileName(path)} is in {list} / {group}");
    }

    private static void ExpectNotIn(StepContext context, BastionApp app, string list, string path)
    {
        IReadOnlyList<string> groups = CategoryGroups.GroupsShowing(app, list, ShowButtonStart, path);
        context.Check(groups.Count == 0, $"{path} should not be in {list}, but is in {string.Join(", ", groups)}.");
        context.Pass($"{Path.GetFileName(path)} is not in {list}");
    }

    private static IEnumerable<string> AllGroupsShowing(StepContext context, BastionApp app, string path)
    {
        foreach (string list in new[] { SafeList, ReviewList, SkippedList })
        {
            foreach (string group in CategoryGroups.GroupsShowing(app, list, ShowButtonStart, path))
                yield return $"{list} / {group}";
        }
    }

    private static Task ScanAndCheckGroups(StepContext context)
    {
        UseGit(context, true);
        BastionApp app = Scan(context);

        context.Note("build output with evidence is safe");
        ExpectIn(context, app, SafeList, "Clean_GroupBuildOutput", Source(@"Evidence\App\bin"));
        ExpectIn(context, app, SafeList, "Clean_GroupBuildOutput", Source(@"Evidence\App\obj"));
        ExpectIn(context, app, SafeList, "Clean_GroupBuildOutput", Source(@"Tracked\Tool\obj"));

        context.Note("build output without evidence, or tracked by git, is for review");
        ExpectIn(context, app, ReviewList, "Clean_GroupBuildOutput", Source(@"NoEvidence\Lib\bin"));
        ExpectIn(context, app, ReviewList, "Clean_GroupBuildOutput", Source(@"NoEvidence\Lib\obj"));
        ExpectIn(context, app, ReviewList, "Clean_GroupBuildOutput", Source(@"Tracked\Tool\bin"));
        ExpectNotIn(context, app, SafeList, Source(@"Tracked\Tool\bin"));
        ExpectNotIn(context, app, SafeList, Source(@"NoEvidence\Lib\bin"));

        context.Note("old temporary files are safe, new ones are not offered");
        ExpectIn(context, app, SafeList, "Clean_GroupTemporaryFiles", Temp("old.bin"));
        ExpectIn(context, app, SafeList, "Clean_GroupTemporaryFiles", Temp("old-folder"));
        ExpectIn(context, app, SafeList, "Clean_GroupTemporaryFiles", Temp("held.bin"));
        ExpectNotIn(context, app, SafeList, Temp("new.bin"));

        context.Note("nothing outside the allowed folders is offered");
        ExpectNotIn(context, app, SafeList, Outside(context));
        ExpectNotIn(context, app, SafeList, ProtectedFile());
        return Task.CompletedTask;
    }

    private static Task CleanNowAndCheckDisk(StepContext context)
    {
        UseGit(context, true);
        // The scan step leaves its results open; a fresh scan stands in when it did not.
        BastionApp app = context.HasApp && context.App.TryFind("CleanNow") != null ? context.App : Scan(context);
        context.Note("Clean now");
        app.ClickId("CleanNow");
        app.WaitForDialog().Confirm();
        app.Find("CleanScanAgain", CleanLimit);
        app.Settle();

        context.Note("check the disk");
        Gone(context, Source(@"Evidence\App\bin"));
        Gone(context, Source(@"Evidence\App\obj"));
        Gone(context, Source(@"Tracked\Tool\obj"));
        Gone(context, Temp("old.bin"));
        Gone(context, Temp("old-folder"));
        Kept(context, Source(@"Evidence\App\App.csproj"));
        Kept(context, Source(@"NoEvidence\Lib\bin\Lib.dll"));
        Kept(context, Source(@"NoEvidence\Lib\obj\Lib.pdb"));
        Kept(context, Source(@"Tracked\Tool\bin\Tool.dll"));
        Kept(context, Source(@"Tracked\.git\index"));
        Kept(context, Temp("new.bin"));
        Kept(context, Temp("held.bin"));
        Kept(context, Outside(context));
        Kept(context, ProtectedFile());
        string status = Shell.Require(Git(context), "-C", Source("Tracked"), "status", "--porcelain").Trim();
        context.Check(status.Length == 0, $"The tracked repository changed: {status}");
        context.Pass("git reports the tracked repository unchanged");

        context.Note("the held file is grouped as in use");
        ExpectIn(context, app, SkippedList, "Clean_Skip_InUse", Temp("held.bin"));
        return Task.CompletedTask;
    }

    internal static void Gone(StepContext context, string path)
    {
        context.Check(!File.Exists(path) && !Directory.Exists(path), $"{path} should have been cleaned but is still there.");
        context.Pass($"gone: {path}");
    }

    internal static void Kept(StepContext context, string path)
    {
        context.Check(File.Exists(path) || Directory.Exists(path), $"{path} should have been left alone but is gone.");
        context.Pass($"kept: {path}");
    }

    private static Task CleanNuGetCache(StepContext context)
    {
        ShellResult locals = Shell.Run("cmd.exe", "/c", "dotnet", "nuget", "locals", "http-cache", "--list");

        if (locals.ExitCode != 0)
            context.Skip("This machine has no .NET SDK, so Bastion cannot ask where the NuGet caches are; the NuGet HTTP cache is checked on machines with the SDK.");

        string cache = locals.Output.Split(':', 2)[1].Trim();
        string entry = Path.Join(cache, Prefix + "entry");
        Seed.File(Path.Join(entry, "list.dat"), 21);
        Seed.GiveToUser(entry);

        UseGit(context, true);
        BastionApp app = Scan(context);
        ExpectIn(context, app, SafeList, "Clean_GroupNuGetCache", entry);
        app.ClickId("CleanNow");
        app.WaitForDialog().Confirm();
        app.Find("CleanScanAgain", CleanLimit);
        Gone(context, entry);
        Kept(context, cache);
        return Task.CompletedTask;
    }

    private static Task ScanWithoutGit(StepContext context)
    {
        // The clean took Tool's obj folder; its evidence comes back so the bin folder is
        // verified build output again.
        Seed.Text(Source(@"Tracked\Tool\obj\project.assets.json"), "{ \"version\": 3 }");
        Seed.GiveToUser(Source(@"Tracked\Tool\obj"));
        UseGit(context, false);
        BastionApp app = Scan(context);

        // Documented behaviour: without git, or outside a repository, the evidence rule
        // alone decides, so the tracked bin folder is offered as safe. Nothing is cleaned.
        ExpectIn(context, app, SafeList, "Clean_GroupBuildOutput", Source(@"Tracked\Tool\bin"));
        ExpectIn(context, app, ReviewList, "Clean_GroupBuildOutput", Source(@"NoEvidence\Lib\bin"));
        context.CloseApp();
        UseGit(context, true);
        return Task.CompletedTask;
    }

    private static Task Tidy(StepContext context)
    {
        Fixtures.Stop(holder);
        holder = null;
        context.CloseApp();
        CleanModeSteps.Tidy();
        Seed.Remove(Source(string.Empty));
        Seed.Remove(Temp("new.bin"));
        Seed.Remove(Temp("held.bin"));
        Seed.Remove(Path.GetDirectoryName(ProtectedFile())!);
        Seed.Remove(Path.GetDirectoryName(Outside(context))!);
        context.Pass("the Clean steps' files are removed");
        return Task.CompletedTask;
    }
    #endregion
}
