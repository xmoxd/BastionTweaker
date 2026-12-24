using System.Diagnostics;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Home: every fixed drive with its size, free space and how full it is, and the number of
/// running processes, compared with what Windows reports at the same moment. Free space
/// and processes change on their own, so those allow a small difference.
/// </summary>
public static class HomeSteps
{
    #region Constants
    public const string Area = "Home";
    private const double BytesPerGigabyte = 1024d * 1024d * 1024d;
    private const double FreeSpaceToleranceGigabytes = 1.0;
    private const double ProcessTolerance = 0.15;
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("home-drives", Area, "Each drive's size, free space and use match the drive", CheckDrives),
            new E2EStep("home-processes", Area, "Running processes match the machine", CheckProcesses),
            new E2EStep("home-last-clean", Area, "Last clean says none before anything was cleaned", CheckLastClean),
            new E2EStep("home-navigation", Area, "The navigation pane groups the pages under System and Personal", CheckNavigationGroups),
        ];
    }

    private static Task CheckDrives(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavHome");
        List<DriveInfo> drives = DriveInfo.GetDrives().Where(drive => drive.DriveType == DriveType.Fixed && drive.IsReady).ToList();
        context.Check(drives.Count > 0, "Windows reports no fixed drive.");

        foreach (DriveInfo drive in drives)
        {
            string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? context.Text("Home_DriveLocalDisk") : drive.VolumeLabel;
            string name = context.Text("Home_DriveName", label, drive.RootDirectory.FullName.TrimEnd('\\'));
            app.FindText(name, TimeSpan.FromSeconds(30));
            IReadOnlyList<string> texts = app.Texts();
            int at = texts.ToList().IndexOf(name);
            context.Check(at >= 0 && at + 3 < texts.Count, $"The card for {name} is incomplete.");

            double total = Number(context, texts[at + 1], "total size");
            double free = Number(context, texts[at + 2], "free space");
            double used = Number(context, texts[at + 3], "use");
            double expectedTotal = Math.Round(drive.TotalSize / BytesPerGigabyte);
            double expectedFree = drive.AvailableFreeSpace / BytesPerGigabyte;
            double expectedUsed = 100d * (drive.TotalSize - drive.TotalFreeSpace) / drive.TotalSize;

            context.Check(Math.Abs(total - expectedTotal) <= 1, $"{name}: Home shows {texts[at + 1]}, Windows reports {expectedTotal:0} GB.");
            context.Check(Math.Abs(free - expectedFree) <= FreeSpaceToleranceGigabytes + 0.5, $"{name}: Home shows {texts[at + 2]}, Windows reports {expectedFree:0.0} GB free.");
            context.Check(Math.Abs(used - expectedUsed) <= 1.5, $"{name}: Home shows {texts[at + 3]}, Windows reports {expectedUsed:0}% used.");
            context.Pass($"{name}: {texts[at + 1]}, {texts[at + 2]}, {texts[at + 3]}");
        }

        return Task.CompletedTask;
    }

    private static Task CheckProcesses(StepContext context)
    {
        BastionApp app = context.EnsureApp();
        app.Navigate("NavClean");
        app.Navigate("NavHome");
        string label = context.Text("Home_ProcessesLabel");
        app.FindText(label);
        int actual = Process.GetProcesses().Length;
        IReadOnlyList<string> texts = app.Texts();
        int at = texts.ToList().IndexOf(label);
        context.Check(at >= 0 && at + 1 < texts.Count, "The running processes card has no number.");
        double shown = Number(context, texts[at + 1], "running processes");
        context.Check(Math.Abs(shown - actual) <= Math.Max(5, actual * ProcessTolerance), $"Home shows {shown:0} running processes, Windows reports {actual}.");
        context.Pass($"Home shows {shown:0} running processes, Windows reports {actual}");
        return Task.CompletedTask;
    }

    private static Task CheckLastClean(StepContext context)
    {
        BastionApp app = context.EnsureApp();
        string label = context.Text("Home_LastCleanLabel");
        app.FindText(label);
        IReadOnlyList<string> texts = app.Texts();
        int at = texts.ToList().IndexOf(label);
        context.Check(at >= 0 && at + 1 < texts.Count, "The last clean card has no value.");
        context.Equal(context.Text("Home_NotCleaned"), texts[at + 1], "Last clean before any clean");
        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// The two headers show, each above its own pages, in the order of the brief.
    /// </summary>
    private static Task CheckNavigationGroups(StepContext context)
    {
        BastionApp app = context.StartApp();
        string systemHeader = context.Text("NavGroupSystem.Content");

        // A narrow window shows the pane folded, without headers, as a person would see it;
        // the pane button opens it.
        if (app.TryFindText(systemHeader) == null && app.TryFind("TogglePaneButton") is AutomationElement toggle)
            app.Click(toggle);

        AutomationElement system = app.FindText(systemHeader);
        AutomationElement personal = app.FindText(context.Text("NavGroupPersonal.Content"));
        string[] systemPages = ["NavHome", "NavClean", "NavStartup", "NavServices", "NavApps", "NavTweaks", "NavUnlock", "NavHistory"];
        string[] personalPages = ["NavVault", "NavSubscriptions"];
        List<int> tops = [system.BoundingRectangle.Top];
        tops.AddRange(systemPages.Select(id => app.Find(id).BoundingRectangle.Top));
        tops.Add(personal.BoundingRectangle.Top);
        tops.AddRange(personalPages.Select(id => app.Find(id).BoundingRectangle.Top));

        for (int index = 1; index < tops.Count; index++)
            context.Check(tops[index] > tops[index - 1], $"The navigation pane is not in the order System, {string.Join(", ", systemPages)}, Personal, {string.Join(", ", personalPages)}.");

        context.Pass("System heads Home to History, and Personal heads Vault and Subscriptions");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static double Number(StepContext context, string text, string what)
    {
        double? number = ShownNumbers.First(text);
        context.Check(number != null, $"Home shows no number for the {what}: '{text}'.");
        return number!.Value;
    }
    #endregion
}
