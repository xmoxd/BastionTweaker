using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Presentation;

/// <summary>
/// Large files inside Clean: the search, its filters, the Recycle Bin and the move to
/// another drive, with the machine replaced by doubles. Nothing on this computer is read,
/// moved or deleted.
/// </summary>
public sealed class LargeFilesViewModelTests : IDisposable
{
    #region Constants
    private const long Megabyte = 1024L * 1024;
    private const long Gigabyte = 1024L * Megabyte;
    private const string Profile = @"C:\Users\alex";
    private const string Recordings = @"C:\Users\alex\Videos\Recordings";
    private const string Backup = @"C:\Users\alex\Documents\backup-2025.zip";
    private const string Racing = @"D:\SteamLibrary\steamapps\common\Adventure Works Racing";
    #endregion

    #region Fields
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 21, 14, 2, 0, TimeSpan.Zero));
    private readonly ScriptedLargeFiles machine = new ScriptedLargeFiles();
    private readonly FakeUnlockMachine unlock = new FakeUnlockMachine();
    private readonly MemoryActivityJournal journal = new MemoryActivityJournal();
    private readonly FixedDriveSummaryProvider drives = new FixedDriveSummaryProvider();
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly RecordingShellLauncher shell = new RecordingShellLauncher();
    private readonly LargeFileActions actions;
    #endregion

    public LargeFilesViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        machine.ScannedAt = time.GetUtcNow();
        drives.Drives.Add(new DriveSummary { RootPath = @"C:\", Label = "Windows", TotalSize = 953 * Gigabyte, FreeSpace = 214 * Gigabyte });
        drives.Drives.Add(new DriveSummary { RootPath = @"D:\", Label = "Projects", TotalSize = 1863 * Gigabyte, FreeSpace = 1188 * Gigabyte });
        StorageLocations locations = new StorageLocations { SystemDrive = @"C:\", WindowsDirectory = @"C:\Windows", ProgramFiles = @"C:\Program Files", ProgramFilesX86 = @"C:\Program Files (x86)", ProgramData = @"C:\ProgramData", CurrentUserProfilePath = Profile };
        actions = new LargeFileActions(machine, unlock, machine, journal, new FixedLocationsProvider(locations), time);
    }

    #region Public Methods
    [Fact]
    public async Task ASearchListsTheBiggestFirstWithTypeSizeAndLastUsedAsync()
    {
        AddFigmaItems();
        LargeFilesViewModel model = CreateModel();

        await model.ScanCommand.ExecuteAsync(null);

        Assert.Equal(100 * Megabyte, Assert.Single(machine.Searches).MinimumSize);
        Assert.Equal(["Adventure Works Racing", "Recordings", "backup-2025.zip", "Win11_English_x64.iso"], model.Rows.Select(row => row.Name));
        Assert.Equal(["Game folder, Steam", "Folder, 312 files", "Compressed archive", "Disc image"], model.Rows.Select(row => row.TypeText));
        Assert.Equal(["2 days ago", "9 months ago", "1 year ago", "14 months ago"], model.Rows.Select(row => row.LastUsedText));
        Assert.Equal("48.3 GB", model.Rows[1].SizeText);
        Assert.Equal(@"C:\Users\alex\Videos", model.Rows[1].Folder);
        Assert.Equal("Showing all 4 items of 1 GB or more. Biggest first.", model.FooterText);
        Assert.StartsWith("Scanned Windows (C:) and Projects (D:) at ", model.ScanNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SizeAndAgeFiltersApplyWithoutSearchingAgainAndUnknownDatesNeverPassAnAgeFilterAsync()
    {
        AddFigmaItems();
        machine.Items.Add(new LargeFileItem { Path = @"D:\Archive\photos.7z", SizeOnDisk = 600 * Megabyte, LogicalSize = 600 * Megabyte, LastChanged = time.GetUtcNow().AddDays(-800) });
        machine.Items.Add(new LargeFileItem { Path = @"D:\Archive\unknown.bin", SizeOnDisk = 2 * Gigabyte, LogicalSize = 2 * Gigabyte });
        LargeFilesViewModel model = CreateModel();
        await model.ScanCommand.ExecuteAsync(null);

        model.SizeIndex = 1;
        Assert.Equal(6, model.Rows.Count);

        model.AgeIndex = 3;
        Assert.Equal(["backup-2025.zip", "Win11_English_x64.iso", "photos.7z"], model.Rows.Select(row => row.Name));

        model.SizeIndex = 4;
        Assert.Equal(["backup-2025.zip"], model.Rows.Select(row => row.Name));

        model.AgeIndex = 4;
        Assert.Empty(model.Rows);
        Assert.Equal("Nothing of 10 GB or more matches.", model.FooterText);
        Assert.Single(machine.Searches);
    }

    [Fact]
    public async Task MoreMatchesThanFitShowTheBiggestHundredAndSaySoAsync()
    {
        for (int index = 0; index < 105; index++)
            machine.Items.Add(new LargeFileItem { Path = $@"D:\Renders\take-{index}.mov", SizeOnDisk = (2 * Gigabyte) + index, LogicalSize = 2 * Gigabyte, LastChanged = time.GetUtcNow() });

        LargeFilesViewModel model = CreateModel();
        await model.ScanCommand.ExecuteAsync(null);

        Assert.Equal(100, model.Rows.Count);
        Assert.Equal("take-104.mov", model.Rows[0].Name);
        Assert.Equal("Showing the 100 largest of 105 items of 1 GB or more. Biggest first.", model.FooterText);
    }

    [Fact]
    public async Task NoDriveChosenSaysSoAndDoesNotSearchAsync()
    {
        LargeFilesViewModel model = CreateModel();
        foreach (LargeFileDriveViewModel drive in model.Drives)
            drive.IsSelected = false;

        await model.ScanCommand.ExecuteAsync(null);

        Assert.Empty(machine.Searches);
        Assert.True(model.IsMessageError);
        Assert.Equal("Choose at least one drive.", model.MessageText);
    }

    [Fact]
    public async Task TheRecycleBinIsUsedOnlyAfterAskingAndTheRowGoesOnlyWhenItWentAsync()
    {
        AddFigmaItems();
        LargeFilesViewModel model = CreateModel();
        await model.ScanCommand.ExecuteAsync(null);
        LargeFileRowViewModel backup = model.Rows.Single(row => row.Name == "backup-2025.zip");

        dialogs.Answer = false;
        await backup.RecycleCommand.ExecuteAsync(null);
        Assert.Empty(unlock.Recycled);
        Assert.Equal("Move backup-2025.zip to the Recycle Bin?", dialogs.Asked[0].Title);

        unlock.RecycleResult = RecycleResult.NoRecycleBin;
        dialogs.Answer = true;
        await backup.RecycleCommand.ExecuteAsync(null);
        Assert.Contains(model.Rows, row => row.Name == "backup-2025.zip");
        Assert.True(model.IsMessageError);
        Assert.Empty(journal.Records);

        unlock.RecycleResult = RecycleResult.Moved;
        await backup.RecycleCommand.ExecuteAsync(null);
        Assert.Equal([Backup], unlock.Recycled);
        Assert.DoesNotContain(model.Rows, row => row.Name == "backup-2025.zip");
        Assert.False(model.IsMessageError);
        Assert.Equal("backup-2025.zip is in the Recycle Bin. Empty the Recycle Bin to free 22.7 GB.", model.MessageText);
        ActivityRecord record = Assert.Single(journal.Records);
        Assert.Equal(ActivityKind.MovedToRecycleBin, record.Kind);
        Assert.Equal(Backup, record.Path);
    }

    [Fact]
    public async Task AGameFolderIsNeverMovedAndOnlySteamOffersToOpenItsLauncherAsync()
    {
        AddFigmaItems();
        machine.Games.Add(new InstalledGame { Name = "Adventure Works Racing", InstallPath = Racing, Source = "Steam" });
        machine.Games.Add(new InstalledGame { Name = "Tailspin Rally", InstallPath = @"D:\Epic\TailspinRally", Source = "Epic Games" });
        machine.Items.Add(new LargeFileItem { Path = @"D:\Epic\TailspinRally", IsFolder = true, SizeOnDisk = 30 * Gigabyte, FileCount = 900, LastChanged = time.GetUtcNow() });
        LargeFilesViewModel model = CreateModel();
        await model.ScanCommand.ExecuteAsync(null);

        dialogs.Answer = true;
        await model.Rows.Single(row => row.Name == "Adventure Works Racing").MoveCommand.ExecuteAsync(null);
        await model.Rows.Single(row => row.Name == "TailspinRally").MoveCommand.ExecuteAsync(null);

        Assert.Empty(dialogs.Moves);
        Assert.Empty(machine.MoveRequests);
        Assert.Equal("Move Adventure Works Racing from Steam", dialogs.Asked.Single().Title);
        Assert.Equal("Open Steam", dialogs.Asked.Single().ConfirmText);
        Assert.Equal(["steam://open/main"], shell.AppLinks);
        (string title, string message) = Assert.Single(dialogs.Messages);
        Assert.Equal("Move Tailspin Rally from Epic Games", title);
        Assert.Contains("In the Epic Games Launcher, open Library", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFinishedMoveRemovesTheRowAndAnotherOutcomeKeepsItAsync()
    {
        AddFigmaItems();
        LargeFilesViewModel model = CreateModel();
        await model.ScanCommand.ExecuteAsync(null);
        dialogs.OnMove = async move => await move.PressPrimaryAsync();

        machine.MoveOutcome = MoveOutcome.Failed;
        await model.Rows.Single(row => row.Name == "Recordings").MoveCommand.ExecuteAsync(null);
        Assert.Contains(model.Rows, row => row.Name == "Recordings");
        Assert.Empty(journal.Records);

        machine.MoveOutcome = MoveOutcome.Moved;
        await model.Rows.Single(row => row.Name == "Recordings").MoveCommand.ExecuteAsync(null);
        Assert.DoesNotContain(model.Rows, row => row.Name == "Recordings");
        ActivityRecord record = Assert.Single(journal.Records);
        Assert.Equal(ActivityKind.FileMoved, record.Kind);
        Assert.Equal(@"D:\Moved from C\Videos\Recordings", record.Destination);
    }

    [Fact]
    public void TheDriveWithTheMostRoomIsChosenAndTheSourceDriveIsNeverOffered()
    {
        drives.Drives.Add(new DriveSummary { RootPath = @"E:\", Label = "Backup", TotalSize = 4000 * Gigabyte, FreeSpace = 2000 * Gigabyte });
        MoveDialogViewModel move = CreateMove(RecordingsItem());

        Assert.Equal(["Projects (D:), 1,188 GB free", "Backup (E:), 2,000 GB free"], move.DriveOptions);
        Assert.Equal(1, move.DestinationIndex);
        Assert.Equal(@"E:\Moved from C\Videos\Recordings", move.GoesToText);
        Assert.True(move.HasEnoughSpace);
        Assert.Equal("Enough free space: needs 48.3 GB, Backup (E:) has 2,000 GB free.", move.SpaceText);
        Assert.Equal("Recordings, 48.3 GB, 312 files", move.MovingText);
    }

    [Fact]
    public void NotEnoughFreeSpaceMeansNoMoveButton()
    {
        drives.Drives[1] = new DriveSummary { RootPath = @"D:\", Label = "Projects", TotalSize = 100 * Gigabyte, FreeSpace = 31 * Gigabyte };
        MoveDialogViewModel move = CreateMove(RecordingsItem());

        Assert.False(move.HasEnoughSpace);
        Assert.True(move.HasNotEnoughSpace);
        Assert.False(move.HasPrimary);
        Assert.Equal("Not enough free space: needs 48.3 GB, Projects (D:) has 31 GB free. Choose another drive.", move.SpaceText);
    }

    [Fact]
    public async Task AFinishedMoveSaysWhereItIsNowAndOpenNewFolderShowsItAsync()
    {
        machine.Items.Add(RecordingsItem());
        MoveDialogViewModel move = CreateMove(RecordingsItem());

        bool closed = await move.PressPrimaryAsync();

        Assert.False(closed);
        Assert.Equal(MovePhase.Finished, move.Phase);
        Assert.True(move.IsSuccess);
        Assert.Equal("Recordings was moved", move.Title);
        Assert.Equal(@"D:\Moved from C\Videos\Recordings", move.NowInText);
        MoveRequest request = Assert.Single(machine.MoveRequests);
        Assert.Equal(@"D:\Moved from C\Videos", request.DestinationFolder);
        Assert.True(request.CreateDestinationFolder);
        Assert.True(await move.PressPrimaryAsync());
        Assert.Equal([@"D:\Moved from C\Videos\Recordings"], shell.Shown);
    }

    [Fact]
    public async Task CancelKeepsTheDialogOpenUntilTheMoveHasStoppedAsync()
    {
        machine.MoveOutcome = null;
        MoveDialogViewModel move = CreateMove(RecordingsItem());

        Task<bool> moving = move.PressPrimaryAsync();
        Assert.Equal(MovePhase.Moving, move.Phase);
        Assert.False(move.PressClose());
        Assert.False(await moving);

        Assert.Equal(MovePhase.Finished, move.Phase);
        Assert.Equal("The move was cancelled", move.Title);
        Assert.Equal(["Recordings is still in C:\\Users\\alex\\Videos, untouched.", "The partial copy on Projects (D:) was removed."], move.ResultLines.Select(line => line.Text));
        Assert.Empty(journal.Records);
        Assert.True(move.PressClose());
    }

    [Fact]
    public async Task ARefusedMoveSaysWhichFileAndWhyAsync()
    {
        machine.MoveOutcome = MoveOutcome.Refused;
        machine.MoveRefusal = MoveRefusal.HardLinks;
        machine.ProblemPath = @"C:\Users\alex\Videos\Recordings\clip.mp4";
        MoveDialogViewModel move = CreateMove(RecordingsItem());

        await move.PressPrimaryAsync();

        Assert.Equal("Recordings can't be moved", move.Title);
        Assert.Contains(move.ResultLines, line => line.IsProblem && line.Text == @"C:\Users\alex\Videos\Recordings\clip.mp4 has more than one name on the drive, so moving one would not free its space.");
        Assert.Empty(journal.Records);
    }

    [Theory]
    [InlineData(@"C:\Users\alex\Videos\Recordings", @"D:\", @"D:\Moved from C\Videos")]
    [InlineData(@"C:\Users\alex\big.iso", @"D:\", @"D:\Moved from C")]
    [InlineData(@"C:\Data\Old\backup.zip", @"E:\", @"E:\Moved from C\Data\Old")]
    public void AMoveKeepsThePlaceUnderYourUserFolderOrTheDrive(string source, string destinationRoot, string expected)
    {
        Assert.Equal(expected, LargeFileActions.GetDestinationFolder(source, destinationRoot, Profile));
    }

    [Fact]
    public async Task TheRecycleBinRefusesGameFoldersAndForbiddenFoldersBeforeAnythingHappensAsync()
    {
        machine.Games.Add(new InstalledGame { Name = "Adventure Works Racing", InstallPath = Racing, Source = "Steam" });
        machine.ForbiddenPaths.Add(@"C:\Program Files\Contoso");

        LargeFileRecycleResult game = await actions.RecycleAsync(new LargeFileItem { Path = Racing + @"\Content", IsFolder = true }, CancellationToken.None);
        LargeFileRecycleResult program = await actions.RecycleAsync(new LargeFileItem { Path = @"C:\Program Files\Contoso\data.pak" }, CancellationToken.None);
        LargeFileRecycleResult holder = await actions.RecycleAsync(new LargeFileItem { Path = @"C:\Program Files", IsFolder = true }, CancellationToken.None);
        LargeFileRecycleResult relative = await actions.RecycleAsync(new LargeFileItem { Path = @"Videos\clip.mp4" }, CancellationToken.None);

        Assert.All([game, program, holder, relative], result => Assert.Equal(LargeFileRecycleResult.Refused, result));
        Assert.Empty(unlock.Recycled);
        Assert.Empty(journal.Records);
    }
    #endregion

    #region Private Methods
    private LargeFilesViewModel CreateModel()
    {
        return new LargeFilesViewModel(machine, actions, drives, dialogs, shell, new ResourceFileStrings(), time);
    }

    private MoveDialogViewModel CreateMove(LargeFileItem item)
    {
        return new MoveDialogViewModel(actions, item, drives.GetDrives(), new DisplayFormatter(new ResourceFileStrings()), shell);
    }

    private LargeFileItem RecordingsItem()
    {
        long size = (long)(48.3 * Gigabyte);
        return new LargeFileItem { Path = Recordings, IsFolder = true, SizeOnDisk = size, LogicalSize = size, FileCount = 312, LastChanged = time.GetUtcNow().AddDays(-276) };
    }

    private void AddFigmaItems()
    {
        DateTimeOffset now = time.GetUtcNow();
        machine.Items.Add(new LargeFileItem { Path = Racing, IsFolder = true, SizeOnDisk = 64 * Gigabyte, LogicalSize = 64 * Gigabyte, FileCount = 2_814, LastChanged = now.AddDays(-2), GameName = "Adventure Works Racing", GameSource = "Steam" });
        machine.Items.Add(RecordingsItem());
        machine.Items.Add(new LargeFileItem { Path = Backup, SizeOnDisk = (long)(22.7 * Gigabyte), LogicalSize = (long)(22.7 * Gigabyte), FileCount = 1, LastChanged = now.AddDays(-380) });
        machine.Items.Add(new LargeFileItem { Path = @"C:\Users\alex\Downloads\Win11_English_x64.iso", SizeOnDisk = (long)(6.2 * Gigabyte), LogicalSize = (long)(6.2 * Gigabyte), FileCount = 1, LastChanged = now.AddDays(-428) });
        machine.Items.Add(new LargeFileItem { Path = @"C:\Users\alex\Music\Live set.flac", SizeOnDisk = 300 * Megabyte, LogicalSize = 300 * Megabyte, FileCount = 1, LastChanged = now.AddDays(-160) });
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
    }
    #endregion
}
