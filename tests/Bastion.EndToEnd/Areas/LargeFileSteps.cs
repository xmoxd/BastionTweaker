using System.Security.Cryptography;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Large files inside Clean, with files whose fate is known in advance, under the user's
/// folder unless said otherwise:
/// - a 150 MB video, moved to the second drive: copied, matched and the original deleted,
/// - a 130 MB video unchanged for 400 days, which the age filter keeps and hides,
/// - a folder of small files holding a junction, which a move refuses,
/// - a 110 MB file with a second name on the drive (a hard link), which a move refuses,
/// - a 3 GB folder whose move is cancelled: the original stays whole, the partial copy goes,
/// - a 120 MB disc image moved to the Recycle Bin,
/// - a 120 MB file in Program Files, which is never listed.
/// The moves need a second drive; the host adds a small virtual disk inside the checkpoint
/// when the guest has only one.
/// </summary>
public static class LargeFileSteps
{
    #region Constants
    public const string Area = "LargeFiles";
    private const string Prefix = "BastionE2E-";
    private const string Video = Prefix + "holiday.mp4";
    private const string OldVideo = Prefix + "old.mkv";
    private const string Image = Prefix + "recycle.iso";
    private const string HardLinked = Prefix + "hardlinked.bin";
    private const string SecondName = Prefix + "second-name.bin";
    private const string Linked = Prefix + "linked";
    private const string Slow = Prefix + "slow";
    private const string Program = Prefix + "program.bin";
    private const string VideoHashKey = "large.videoHash";
    private const int SlowFiles = 300;
    private const int SlowFileMegabytes = 10;
    private const int LinkedFiles = 12;
    private const string Marker = "\u00a7";
    private const int ReadAttempts = 3;
    private const int MaxValues = 5;
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ScanLimit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MoveLimit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan OldAge = TimeSpan.FromDays(400);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("large-seed", Area, "Seeds big files and folders, a link, a hard link and a file in Program Files", SeedFiles) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("large-scan", Area, "Large files lists the big items, filters them by size and age, and never lists Program Files", ScanAndFilter) { Limit = TimeSpan.FromMinutes(15) },
            new E2EStep("large-move", Area, "Move to another drive copies, checks and then deletes the original", MoveVideo) { Limit = TimeSpan.FromMinutes(15) },
            new E2EStep("large-refuse", Area, "A folder holding a link and a file with two names are refused, and nothing changes", RefuseLinks) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("large-cancel", Area, "A cancelled move leaves the original whole and removes the partial copy", CancelMove) { Limit = TimeSpan.FromMinutes(15) },
            new E2EStep("large-recycle", Area, "Move to Recycle Bin puts the file in the Recycle Bin", RecycleImage) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("large-tidy", Area, "Removes what the Large files steps left", Tidy),
        ];
    }

    private static string Root(string relative)
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "BastionE2E-Large", relative);
    }

    private static string ProgramFile()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BastionE2E-Large", Program);
    }

    private static string Outside(StepContext context)
    {
        return context.Paths.WorkPath(@"large-outside\keep.txt");
    }

    /// <summary>
    /// The fixed drive that is not the system drive, or null when the guest has one drive.
    /// </summary>
    private static DriveInfo? SecondDrive()
    {
        string system = Path.GetPathRoot(Environment.SystemDirectory) ?? string.Empty;
        return DriveInfo.GetDrives().FirstOrDefault(drive => drive.DriveType == DriveType.Fixed && drive.IsReady && !string.Equals(drive.RootDirectory.FullName, system, StringComparison.OrdinalIgnoreCase));
    }

    private static DriveInfo RequireSecondDrive(StepContext context)
    {
        DriveInfo? drive = SecondDrive();

        if (drive == null)
            context.Skip("The test machine has one drive and the host could not add a second one, so moving between drives is not checked in this run.");

        return drive!;
    }

    private static string Hash(string path)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    /// <summary>
    /// The start of a text from the resources, up to where its first value goes in. Extra
    /// values are ignored, so every text gets as many as any of them takes.
    /// </summary>
    private static string Start(StepContext context, string key)
    {
        object[] values = Enumerable.Repeat<object>(Marker, MaxValues).ToArray();
        return context.Text(key, values).Split(Marker)[0];
    }

    private static Task SeedFiles(StepContext context)
    {
        Seed.Remove(Root(string.Empty));
        DriveInfo? second = SecondDrive();
        context.Note(second == null ? "the guest has one drive" : $"the second drive is {second.Name}");

        context.Note("two videos, one of them old, and a disc image");
        Seed.File(Root(Path.Join("Videos", Video)), 150);
        context.Set(VideoHashKey, Hash(Root(Path.Join("Videos", Video))));
        Seed.File(Root(Path.Join("Videos", OldVideo)), 130, DateTime.UtcNow - OldAge);
        Seed.File(Root(Image), 120);

        context.Note("a folder of small files that holds a junction to a folder outside");
        for (int index = 0; index < LinkedFiles; index++)
            Seed.File(Root(Path.Join(Linked, $"part{index:D2}.bin")), 10);
        Seed.Text(Outside(context), "outside the folder being moved");
        Seed.Junction(Root(Path.Join(Linked, "link")), Path.GetDirectoryName(Outside(context))!);

        context.Note("a file with a second name on the drive");
        Seed.File(Root(HardLinked), 110);
        Directory.CreateDirectory(Root("Other"));
        Shell.Require("cmd.exe", "/c", "mklink", "/H", Root(Path.Join("Other", SecondName)), Root(HardLinked));

        context.Note($"a {SlowFiles * SlowFileMegabytes / 1000} GB folder of {SlowFiles} files");
        for (int index = 0; index < SlowFiles; index++)
            Seed.File(Root(Path.Join(Slow, $"chunk{index:D3}.bin")), SlowFileMegabytes);

        context.Note("a big file in Program Files");
        Seed.File(ProgramFile(), 120);
        Seed.GiveToUser(Root(string.Empty));
        context.Pass("large files seeded");
        return Task.CompletedTask;
    }

    private static BastionApp OpenLargeFiles(StepContext context)
    {
        BastionApp app = context.HasApp ? context.App : context.StartApp();
        app.Navigate("NavClean");
        app.ClickId("CleanViewLargeFiles");
        app.Find("LargeFilesScan", PageWait);
        return app;
    }

    private static BastionApp ScanLargeFiles(StepContext context)
    {
        BastionApp app = OpenLargeFiles(context);
        context.Note("scan every drive");
        app.ClickId("LargeFilesScan");
        // A small drive can be scanned before Cancel is ever drawn; the note under the filters
        // appears once the results are in.
        app.WaitUntil(() => app.TryFind("LargeFilesCancel") == null && app.TryFind("LargeFilesNote") != null, ScanLimit, "the large files scan to finish");
        app.Settle();

        // The list starts at 1 GB or more; the seeded items start at 110 MB.
        ChooseFilter(context, app, "LargeFilesSize", "LargeFiles_Size100MB");
        ChooseFilter(context, app, "LargeFilesAge", "LargeFiles_AgeAny");
        return app;
    }

    /// <summary>
    /// The texts of the page while scrolling through it. The rows' list is a layout element
    /// that UI Automation reads only in its raw view, where a search inside it can fail while
    /// it lays out; the page around it holds the same texts.
    /// </summary>
    private static IReadOnlyList<string> RowTexts(BastionApp app)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return app.TextsWhileScrolling(app.Window);
            }
            catch (System.Runtime.InteropServices.COMException) when (attempt < ReadAttempts)
            {
                app.Settle();
            }
        }
    }

    private static void ExpectRows(StepContext context, BastionApp app, IEnumerable<string> shown, IEnumerable<string> hidden, string what)
    {
        IReadOnlyList<string> texts = RowTexts(app);

        foreach (string name in shown)
            context.Check(texts.Contains(name, StringComparer.OrdinalIgnoreCase), $"{what}: {name} is not listed.");

        foreach (string name in hidden)
            context.Check(!texts.Contains(name, StringComparer.OrdinalIgnoreCase), $"{what}: {name} is listed but should not be.");

        context.Pass($"{what}: the list is right");
    }

    private static void ChooseFilter(StepContext context, BastionApp app, string comboId, string optionKey)
    {
        context.Note($"{comboId}: {context.Text(optionKey)}");
        app.Choose(app.Find(comboId), context.Text(optionKey));
        app.Settle();
    }

    private static Task ScanAndFilter(StepContext context)
    {
        BastionApp app = ScanLargeFiles(context);
        ExpectRows(context, app, [Video, OldVideo, Image, HardLinked, Linked, Slow], [Program], "every size, any age");

        ChooseFilter(context, app, "LargeFilesSize", "LargeFiles_Size1GB");
        ExpectRows(context, app, [Slow], [Video, OldVideo, Image], "1 GB or more");
        ChooseFilter(context, app, "LargeFilesSize", "LargeFiles_Size100MB");

        ChooseFilter(context, app, "LargeFilesAge", "LargeFiles_Age1Year");
        ExpectRows(context, app, [OldVideo], [Video, Image, Slow], "not used in a year");
        ChooseFilter(context, app, "LargeFilesAge", "LargeFiles_AgeAny");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Opens the row's menu and picks one of its items.
    /// </summary>
    private static void UseMenu(StepContext context, BastionApp app, string rowName, string itemId)
    {
        context.Note($"{rowName}: {itemId}");
        AutomationElement more = app.Find("LargeFilesMore", rowName, PageWait);
        app.BringIntoView(more);
        app.Click(more);
        AutomationElement item = app.WaitFor(() => app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(itemId))), PageWait, $"the menu item {itemId}");
        app.ClickMenuItem(item, itemId);
    }

    /// <summary>
    /// Opens Move to another drive for the row and returns the dialog with where the item
    /// goes, as the dialog says.
    /// </summary>
    private static (AppDialog Dialog, string GoesTo) OpenMove(StepContext context, BastionApp app, string rowName, DriveInfo drive)
    {
        UseMenu(context, app, rowName, "LargeFilesMoveToDrive");
        AppDialog dialog = app.WaitForDialog();
        AutomationElement goesTo = app.WaitFor(() => dialog.Element.FindFirstDescendant(condition => condition.ByAutomationId("MoveGoesTo")), PageWait, "where the item goes");
        string path = app.WaitFor(() => string.IsNullOrEmpty(goesTo.Properties.Name.ValueOrDefault) ? null : goesTo, PageWait, "the destination path").Properties.Name.Value;
        context.Note($"the dialog reads: {string.Join(" | ", dialog.Texts)}");
        context.Check(path.StartsWith(drive.RootDirectory.FullName, StringComparison.OrdinalIgnoreCase), $"The dialog moves {rowName} to {path}, not to {drive.Name}.");
        context.Check(dialog.Shows(Start(context, "MoveDialog_EnoughSpace")), "The dialog does not say there is enough free space.");
        context.Pass($"{rowName} goes to {path}, with the free space checked first");
        return (dialog, path);
    }

    /// <summary>
    /// Presses a dialog button that keeps the dialog open, such as Move.
    /// </summary>
    private static void PressAndStay(BastionApp app, AppDialog dialog, string buttonId)
    {
        AutomationElement button = app.WaitFor(() => dialog.Element.FindFirstDescendant(condition => condition.ByAutomationId(buttonId)), PageWait, $"the dialog button {buttonId}");
        app.Click(button);
    }

    private static void WaitForResult(StepContext context, BastionApp app, AppDialog dialog)
    {
        string close = context.Text("MoveDialog_Close");
        app.WaitUntil(() => string.Equals(dialog.ButtonText("CloseButton"), close, StringComparison.Ordinal), MoveLimit, "the move to finish");
        context.Note($"the result reads: {string.Join(" | ", dialog.Texts)}");
    }

    private static Task MoveVideo(StepContext context)
    {
        DriveInfo drive = RequireSecondDrive(context);
        BastionApp app = context.HasApp && context.App.TryFind("LargeFilesRows") != null ? context.App : ScanLargeFiles(context);
        string source = Root(Path.Join("Videos", Video));
        (AppDialog dialog, string goesTo) = OpenMove(context, app, Video, drive);

        PressAndStay(app, dialog, "PrimaryButton");
        WaitForResult(context, app, dialog);
        context.Check(dialog.Shows(context.Text("MoveDialog_MovedTitle", Video)), "The dialog does not say the video was moved.");
        context.Check(dialog.Shows(context.Text("MoveDialog_MovedCopied_One")), "The dialog does not say the copy matched by size and checksum.");
        dialog.Press("CloseButton");

        context.Check(!File.Exists(source), $"The original {source} is still there.");
        context.Check(File.Exists(goesTo), $"The moved video is not at {goesTo}.");
        context.Equal(150L * 1024 * 1024, new FileInfo(goesTo).Length, "the moved video's size");
        context.Equal(context.Get(VideoHashKey), Hash(goesTo), "the moved video's checksum");
        context.Pass("the video is on the second drive, whole, and gone from the first");
        return Task.CompletedTask;
    }

    private static Task RefuseLinks(StepContext context)
    {
        DriveInfo drive = RequireSecondDrive(context);
        BastionApp app = context.HasApp && context.App.TryFind("LargeFilesRows") != null ? context.App : ScanLargeFiles(context);

        context.Note("the folder that holds a junction");
        (AppDialog dialog, string goesTo) = OpenMove(context, app, Linked, drive);
        PressAndStay(app, dialog, "PrimaryButton");
        WaitForResult(context, app, dialog);
        context.Check(dialog.Shows(context.Text("MoveDialog_RefusedTitle", Linked)), "The dialog does not say the folder can't be moved.");
        context.Check(dialog.Shows(Start(context, "MoveDialog_Refusal_HoldsLink")), "The dialog does not say the folder holds a link.");
        context.Check(dialog.Shows(context.Text("MoveDialog_NothingChanged")), "The dialog does not say nothing was copied or deleted.");
        dialog.Press("CloseButton");
        context.Check(!Directory.Exists(goesTo), $"Something was copied to {goesTo}.");
        context.Equal(LinkedFiles, Directory.GetFiles(Root(Linked)).Length, "files left in the folder that holds a link");
        context.Check(new DirectoryInfo(Root(Path.Join(Linked, "link"))).LinkTarget != null, "The junction is no longer a junction.");
        context.Check(File.Exists(Outside(context)), "The folder the junction points to lost its file.");
        context.Pass("the folder holding a link was refused and nothing changed");

        context.Note("the file with two names");
        (dialog, goesTo) = OpenMove(context, app, HardLinked, drive);
        PressAndStay(app, dialog, "PrimaryButton");
        WaitForResult(context, app, dialog);
        string hardLinks = context.Text("MoveDialog_Refusal_HardLinks", Marker).Split(Marker)[1];
        context.Check(dialog.Texts.Any(text => text.Contains(hardLinks, StringComparison.Ordinal)), "The dialog does not say the file has more than one name.");
        dialog.Press("CloseButton");
        context.Check(!File.Exists(goesTo), $"Something was copied to {goesTo}.");
        context.Check(File.Exists(Root(HardLinked)) && File.Exists(Root(Path.Join("Other", SecondName))), "A name of the hard-linked file is gone.");
        context.Pass("the file with two names was refused and nothing changed");
        return Task.CompletedTask;
    }

    private static Task CancelMove(StepContext context)
    {
        DriveInfo drive = RequireSecondDrive(context);
        BastionApp app = context.HasApp && context.App.TryFind("LargeFilesRows") != null ? context.App : ScanLargeFiles(context);
        (AppDialog dialog, string goesTo) = OpenMove(context, app, Slow, drive);

        PressAndStay(app, dialog, "PrimaryButton");
        string copying = context.Text("MoveDialog_Step1");
        app.WaitUntil(() => dialog.Shows(copying), PageWait, "the copy to start");
        context.Note("Cancel while copying");
        PressAndStay(app, dialog, "CloseButton");
        WaitForResult(context, app, dialog);
        context.Check(dialog.Shows(context.Text("MoveDialog_CancelledTitle")), "The dialog does not say the move was cancelled.");
        dialog.Press("CloseButton");

        context.Equal(SlowFiles, Directory.GetFiles(Root(Slow)).Length, "files left in the folder whose move was cancelled");
        long size = Directory.GetFiles(Root(Slow)).Sum(file => new FileInfo(file).Length);
        context.Equal((long)SlowFiles * SlowFileMegabytes * 1024 * 1024, size, "the size of the folder whose move was cancelled");
        context.Check(!Directory.Exists(goesTo), $"The partial copy {goesTo} is still there.");
        context.Pass("the original is whole and the partial copy is gone");
        return Task.CompletedTask;
    }

    private static Task RecycleImage(StepContext context)
    {
        BastionApp app = context.HasApp && context.App.TryFind("LargeFilesRows") != null ? context.App : ScanLargeFiles(context);
        UseMenu(context, app, Image, "LargeFilesRecycle");
        AppDialog dialog = app.WaitForDialog();
        context.Check(dialog.Shows(context.Text("LargeFiles_RecycleTitle", Image)), "The confirmation does not name the file.");
        dialog.Confirm();
        app.Find("LargeFilesMessage", PageWait);
        context.Eventually(() => !File.Exists(Root(Image)), PageWait, "the disc image to leave its folder");

        ShellResult bin = Shell.Run("powershell.exe", "-NoProfile", "-Command", "(New-Object -ComObject Shell.Application).NameSpace(10).Items() | ForEach-Object { $_.Name }");
        context.Check(bin.Output.Contains(Path.GetFileNameWithoutExtension(Image), StringComparison.OrdinalIgnoreCase), $"The disc image is not in the Recycle Bin: {bin.Output.Trim()}");
        context.Pass("the disc image is in the Recycle Bin");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task Tidy(StepContext context)
    {
        context.CloseApp();
        Seed.Remove(Root(string.Empty));
        Seed.Remove(Path.GetDirectoryName(ProgramFile())!);
        Seed.Remove(Path.GetDirectoryName(Outside(context))!);
        DriveInfo? drive = SecondDrive();

        if (drive != null)
        {
            foreach (string moved in Directory.GetDirectories(drive.RootDirectory.FullName, "Moved from *"))
                Seed.Remove(moved);
        }

        context.Pass("the Large files steps' files are removed");
        return Task.CompletedTask;
    }
    #endregion
}
