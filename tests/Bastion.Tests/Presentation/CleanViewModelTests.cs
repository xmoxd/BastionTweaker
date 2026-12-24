using System.Diagnostics;
using System.Globalization;
using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Messages;
using Bastion.Presentation.Models;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Cleaning;
using CommunityToolkit.Mvvm.Messaging;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Clean page's flow: scan, results grouped as designed, the Quick, Full and Custom
/// modes, a confirmation that lists exactly what will happen, one-step clean, then freed
/// space and skipped items. A row the plan does not offer can never be ticked, cancelling a
/// scan leaves nothing behind, and a finished clean is announced to the rest of the app.
/// </summary>
public sealed class CleanViewModelTests : IDisposable
{
    #region Constants
    private const long Gigabyte = 1024L * 1024L * 1024L;
    private const string AppTestsBin = @"C:\repos\App\App.Tests\bin";
    private const string AppCoreObj = @"C:\repos\App\App.Core\obj";
    private const string HttpCache = @"C:\Users\alex\AppData\Local\NuGet\v3-cache";
    private const string VirtualDisk = @"D:\Hyper-V\Lab\Win11.vhdx";
    private const string InstallerFolder = @"C:\Windows\Installer";
    private const string OtherAccountTemp = @"C:\Users\Contoso\AppData\Local\Temp";
    private const string WindowsTemp = @"C:\Windows\Temp";
    private const string BobTemp = @"C:\Users\Fabrikam\AppData\Local\Temp";
    private const string ComponentStore = @"C:\Windows\WinSxS";
    private const string Packages = @"C:\Users\alex\.nuget\packages";
    private const string UnusedVersion = Packages + @"\newtonsoft.json\12.0.3";
    private const string UsedVersion = Packages + @"\newtonsoft.json\13.0.3";
    private const string RecentVersion = Packages + @"\serilog\4.0.0";
    private const string UnverifiedBin = @"C:\repos\Old\bin";
    private const string TrackedBin = @"C:\repos\Tracked\bin";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly FakeCleaningEngine engine = new FakeCleaningEngine();
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly RecordingShellLauncher shell = new RecordingShellLauncher();
    private readonly WeakReferenceMessenger messenger = new WeakReferenceMessenger();
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));
    private readonly CleanJournal journal;
    private CleanViewModel clean;
    #endregion

    public CleanViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        journal = new CleanJournal(new FixedAppDataFolder(folder.Root), TestResets.SetAside());
        engine.NextScan = CreateScan();
        clean = new CleanViewModel(engine, journal, dialogs, shell, new ResourceFileStrings(), messenger, clock);
    }

    #region Public Methods
    [Fact]
    public async Task AScanShowsWhatIsSafeAndWhatNeedsReviewInTheDesignsWords()
    {
        Assert.Equal(CleanPageState.Ready, clean.State);
        Assert.Equal("Not scanned yet", clean.LastScanText);

        await clean.ScanCommand.ExecuteAsync(null);

        Assert.Equal(CleanPageState.Results, clean.State);
        Assert.Equal("3 items, 4.5 GB. These are deleted when you press Clean now.", clean.SafeSummaryText);
        Assert.Equal(["Build output", "NuGet cache"], clean.SafeGroups.Select(group => group.Name));
        Assert.Equal(["2 folders", "1 item in the download cache"], clean.SafeGroups.Select(group => group.CountText));
        Assert.Equal("4.0 GB", clean.SafeGroups[0].SizeText);
        Assert.True(clean.SafeGroups[0].IsExpanded);
        Assert.Equal(["App.Tests\\bin", "App.Core\\obj"], clean.SafeGroups[0].Rows.Select(row => row.Name));
        Assert.Equal("Build output; restore files found beside it", clean.SafeGroups[0].Rows[0].Reason);

        Assert.Equal(["Virtual machines", "NuGet packages", "Android emulators", "Build output", "Other folders", "Page file and hibernation file", "Older developer kits", "Games on the system drive"], clean.ReviewGroups.Select(group => group.Name));
        Assert.Equal("1 device and 1 system image", clean.ReviewGroups[2].CountText);
        Assert.Equal("None found", clean.ReviewGroups[7].CountText);
        Assert.Equal("0 GB", clean.ReviewGroups[7].SizeText);
        Assert.Empty(clean.ReviewGroups[0].AllRows);
        VirtualMachineViewModel machine = Assert.Single(clean.ReviewGroups[0].Machines);
        Assert.Equal("Win11 (Hyper-V)", machine.Title);
        Assert.Equal("Disk 56.0 GB, no checkpoints", machine.Summary);
        Assert.Equal("1 machine, 0 checkpoints. Bastion never deletes these.", clean.ReviewGroups[0].CountText);

        // A safe finding the plan does not cover is listed for review; protected ones never are.
        Assert.Equal(OtherAccountTemp, Assert.Single(clean.ReviewGroups[4].Rows).Path);
        List<string> listed = clean.SafeGroups.Concat(clean.ReviewGroups).SelectMany(group => group.AllRows).Select(row => row.Path).ToList();
        Assert.DoesNotContain(InstallerFolder, listed);
    }

    [Fact]
    public async Task VirtualMachinesAreListedByMachineWithEachHyperVCheckpointAndNothingCanBeDeleted()
    {
        CleanScanResult scan = CreateScan();
        List<StorageFinding> findings = scan.Report.Findings.Where(finding => finding.Category != StorageCategory.VirtualMachine).ToList();
        findings.Add(VirtualFile(@"D:\Hyper-V\Lab\Lab.vhdx", 40, "Hyper-V", "disk", "Lab", null, null));
        findings.Add(VirtualFile(@"D:\Hyper-V\Lab\Lab_1.avhdx", 8, "Hyper-V", "checkpoint", "Lab", "Clean install", "2026-10-14T16:05:00.0000000+00:00"));
        findings.Add(VirtualFile(@"D:\Hyper-V\Lab\Lab_2.avhdx", 12, "Hyper-V", "checkpoint", "Lab", "Before update", "2026-11-03T09:30:00.0000000+00:00"));
        findings.Add(VirtualFile(@"D:\Hyper-V\Old\Old_9.avhdx", 2, "Hyper-V", "checkpoint", null, null, null));
        findings.Add(VirtualFile(@"C:\VMs\Northwind Dev\Northwind Dev.vmdk", 30, "VMware", "disk", "Northwind Dev", null, null));
        findings.Add(VirtualFile(@"C:\VMs\Northwind Dev\Northwind Dev-000001.vmdk", 3, "VMware", "checkpoint", "Northwind Dev", null, null));
        engine.NextScan = new CleanScanResult { Request = scan.Request, Report = new StorageScanReport { Findings = findings }, Plan = scan.Plan };
        shell.HasHyperVManager = true;
        clean = new CleanViewModel(engine, journal, dialogs, shell, new ResourceFileStrings(), messenger, clock);

        await clean.ScanCommand.ExecuteAsync(null);
        clean.ModeIndex = 2;
        CategoryGroupViewModel group = Review("Virtual machines");

        Assert.Equal(["Lab (Hyper-V)", "Northwind Dev (VMware)", "Old (Hyper-V)"], group.Machines.Select(machine => machine.Title));
        Assert.Equal("Disk 40.0 GB, 2 checkpoints 20.0 GB", group.Machines[0].Summary);
        Assert.Equal([("Before update", "Checkpoint. Created on 3 November 2026", "12.0 GB"), ("Clean install", "Checkpoint. Created on 14 October 2026", "8.0 GB")], group.Machines[0].Checkpoints.Select(row => (row.Name, row.Detail, row.SizeText)));
        Assert.Equal("Disk 33.0 GB. VMware snapshots are not listed; manage them in VMware.", group.Machines[1].Summary);
        Assert.Empty(group.Machines[1].Checkpoints);
        Assert.Equal("Checkpoint. Hyper-V did not say which one this is.", Assert.Single(group.Machines[2].Checkpoints).Detail);
        Assert.Equal("3 machines, 3 checkpoints. Bastion never deletes these.", group.CountText);
        Assert.Equal("95.0 GB", group.SizeText);
        Assert.False(group.CanTick);
        Assert.Empty(group.AllRows);
        Assert.Equal("Open Hyper-V Manager", group.NoteActionText);

        group.NoteActionCommand!.Execute(null);
        Assert.Equal(1, shell.HyperVManagerOpened);
        Assert.DoesNotContain(clean.SafeGroups.Concat(clean.ReviewGroups).SelectMany(review => review.AllRows), row => row.Path.Contains("Hyper-V", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutHyperVManagerThereIsNoButtonToOpenIt()
    {
        await clean.ScanCommand.ExecuteAsync(null);

        Assert.False(Review("Virtual machines").HasNoteAction);
        Assert.True(Review("Virtual machines").HasNote);
    }

    [Fact]
    public async Task TheScanSaysWhatIsStillRunningAndHowFarBuildOutputHasCome()
    {
        List<StorageCategory> all = [StorageCategory.NuGetCache, StorageCategory.BuildOutput, StorageCategory.TemporaryFiles];
        engine.DuringScan = async progress =>
        {
            await ReportAsync(progress, Step(StorageCategory.BuildOutput, 0, 0, all, 0), "Checking build output (0 of 3 done)");
            await ReportAsync(progress, Step(StorageCategory.BuildOutput, 120, 259, all, 0), "Checking build output, folder 120 of 259 (0 of 3 done)");
            await ReportAsync(progress, Finished(StorageCategory.BuildOutput, [StorageCategory.NuGetCache, StorageCategory.TemporaryFiles], 1), "Checking NuGet caches (1 of 3 done)");
            await ReportAsync(progress, Finished(StorageCategory.NuGetCache, [StorageCategory.TemporaryFiles], 2), "Checking temporary files (2 of 3 done)");
            await ReportAsync(progress, Finished(StorageCategory.TemporaryFiles, [], 3), "Working out what can be cleaned");
            Assert.True(clean.IsProgressIndeterminate);
            Assert.Equal(100, clean.ProgressValue);
        };

        await clean.ScanCommand.ExecuteAsync(null);

        Assert.Equal(CleanPageState.Results, clean.State);
    }

    [Fact]
    public async Task WindowsAndOtherUsersTemporaryFilesHaveGroupsOfTheirOwn()
    {
        engine.NextScan = WithNewCategories(CreateScan());

        await clean.ScanCommand.ExecuteAsync(null);

        CategoryGroupViewModel windows = Assert.Single(clean.SafeGroups, group => group.Name == "Windows temporary files");
        Assert.Equal(("1,382 files", WindowsTemp + @"\setup.log"), (windows.CountText, Assert.Single(windows.Rows).Path));
        CategoryGroupViewModel others = Assert.Single(clean.SafeGroups, group => group.Name == "Other users' temporary files");
        Assert.Equal("412 files older than 24 hours", others.CountText);
        Assert.Equal("Temporary; not changed for over a day", Assert.Single(others.Rows).Reason);
    }

    [Fact]
    public async Task AScanNeverMeasuresTheComponentStoreAndSaysItIsNotMeasuredYet()
    {
        engine.NextScan = WithNewCategories(CreateScan());
        engine.NextRun = CreateRun(engine.NextScan.Plan);
        dialogs.Answer = true;

        await clean.ScanCommand.ExecuteAsync(null);

        Assert.Equal(0, engine.MeasureCount);
        Assert.True(clean.IsComponentStoreNotMeasured);
        Assert.Equal("Not measured yet", clean.ComponentStoreStatusText);
        Assert.Equal(string.Empty, clean.ComponentStoreSizeText);
        Assert.False(clean.CanSelectComponentStore);
        Assert.True(clean.MeasureComponentStoreCommand.CanExecute(null));
        Assert.DoesNotContain(ComponentStore, clean.SafeGroups.Concat(clean.ReviewGroups).SelectMany(group => group.AllRows).Select(row => row.Path));
        Assert.Equal("5 items, 4.6 GB. These are deleted when you press Clean now.", clean.SafeSummaryText);

        await clean.CleanNowCommand.ExecuteAsync(null);

        Assert.Equal([null], engine.ComponentStoreChoices);
        Assert.Equal("Clean 5 items?", dialogs.Asked[0].Title);
    }

    [Fact]
    public async Task TheLastMeasurementShowsWithItsDateAndIsOffUntilTicked()
    {
        engine.StoredMeasurement = Measurement(3 * Gigabyte + Gigabyte / 2, new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

        await clean.ScanCommand.ExecuteAsync(null);

        Assert.True(clean.IsComponentStoreMeasured);
        Assert.Equal("3.5 GB", clean.ComponentStoreSizeText);
        Assert.Equal("Measured on 10 Dec 2026", clean.ComponentStoreStatusText);
        Assert.True(clean.CanSelectComponentStore);
        Assert.False(clean.IsComponentStoreSelected);
        Assert.Equal(0, engine.MeasureCount);
    }

    [Fact]
    public async Task AMeasurementOlderThanThirtyDaysSaysSo()
    {
        engine.StoredMeasurement = Measurement(Gigabyte, new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero));

        await clean.ScanCommand.ExecuteAsync(null);

        Assert.Equal("Measured on 2 Oct 2026, more than 30 days ago", clean.ComponentStoreStatusText);
        Assert.True(clean.CanSelectComponentStore);
    }

    [Fact]
    public async Task AMeasurementWithNothingToReclaimCannotBeTicked()
    {
        engine.StoredMeasurement = Measurement(0, new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero));

        await clean.ScanCommand.ExecuteAsync(null);

        Assert.True(clean.IsComponentStoreMeasured);
        Assert.False(clean.CanSelectComponentStore);
    }

    [Fact]
    public async Task TickingTheComponentStoreAddsItToTheCleanAndSaysItCannotBeStopped()
    {
        ComponentStoreMeasurement measurement = Measurement(3 * Gigabyte + Gigabyte / 2, new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        engine.StoredMeasurement = measurement;
        engine.NextScan = WithNewCategories(CreateScan());
        engine.NextRun = CreateRun(engine.NextScan.Plan);
        dialogs.Answer = true;
        await clean.ScanCommand.ExecuteAsync(null);

        clean.IsComponentStoreSelected = true;
        await clean.CleanNowCommand.ExecuteAsync(null);

        (string title, string message, string _, string _) = Assert.Single(dialogs.Asked);
        Assert.Equal("Clean 6 items?", title);
        Assert.Equal(("Run", "Windows component cleanup, which takes several minutes and can't be stopped once started", "3.5 GB", false), ToTuple(Assert.Single(dialogs.Lists)[^1]));
        Assert.EndsWith("Frees about 8.1 GB.", message, StringComparison.Ordinal);
        Assert.Same(measurement, Assert.Single(engine.ComponentStoreChoices));
        Assert.False(clean.IsComponentStoreSelected);
    }

    [Fact]
    public async Task OnlyTheComponentStoreCanStillBeCleanedWhenTicked()
    {
        engine.StoredMeasurement = Measurement(Gigabyte, new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        engine.NextScan = WithNewCategories(CreateScan(), false);
        await clean.ScanCommand.ExecuteAsync(null);

        Assert.False(clean.CleanNowCommand.CanExecute(null));

        clean.IsComponentStoreSelected = true;

        Assert.True(clean.CleanNowCommand.CanExecute(null));
    }

    [Fact]
    public async Task MeasureShowsTheWaitAndAFinishedMeasurementReplacesTheLastOne()
    {
        engine.StoredMeasurement = Measurement(Gigabyte, new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero));
        engine.NextMeasurement = Measurement(2 * Gigabyte, clock.GetUtcNow());
        await clean.ScanCommand.ExecuteAsync(null);

        await clean.MeasureComponentStoreCommand.ExecuteAsync(null);

        Assert.Equal(1, engine.MeasureCount);
        Assert.True(clean.IsComponentStoreMeasured);
        Assert.Equal("2.0 GB", clean.ComponentStoreSizeText);
        Assert.Equal("Measured on 18 Dec 2026", clean.ComponentStoreStatusText);
        Assert.Same(engine.NextMeasurement, engine.StoredMeasurement);
    }

    [Fact]
    public async Task WhileMeasuringTheItemWaitsAndStopKeepsTheLastMeasurement()
    {
        engine.StoredMeasurement = Measurement(Gigabyte, new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        engine.HoldMeasureUntilCancelled = true;
        await clean.ScanCommand.ExecuteAsync(null);
        clean.IsComponentStoreSelected = true;

        Task measuring = clean.MeasureComponentStoreCommand.ExecuteAsync(null);

        Assert.True(clean.IsMeasuringComponentStore);
        Assert.Equal("This takes about 10 minutes", clean.ComponentStoreStatusText);
        Assert.False(clean.CanSelectComponentStore);
        Assert.False(clean.IsComponentStoreSelected);
        Assert.False(clean.CleanNowCommand.CanExecute(null));
        Assert.False(clean.MeasureComponentStoreCommand.CanExecute(null));

        clean.MeasureComponentStoreCancelCommand.Execute(null);
        await measuring.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(clean.IsComponentStoreMeasured);
        Assert.Equal("Measured on 10 Dec 2026", clean.ComponentStoreStatusText);
        Assert.Equal("1.0 GB", clean.ComponentStoreSizeText);
        Assert.True(clean.CanSelectComponentStore);
        Assert.Equal(string.Empty, clean.ErrorText);
    }

    [Fact]
    public async Task AFailedMeasurementSaysWhyAndKeepsTheLastState()
    {
        engine.MeasureFailure = new InvalidOperationException("DISM ended with code 5.");
        await clean.ScanCommand.ExecuteAsync(null);

        await clean.MeasureComponentStoreCommand.ExecuteAsync(null);

        Assert.Equal("The component store could not be measured: DISM ended with code 5.", clean.ErrorText);
        Assert.True(clean.IsComponentStoreNotMeasured);
        Assert.Equal("Not measured yet", clean.ComponentStoreStatusText);
    }

    [Fact]
    public async Task ReviewRowsOnlyOpenTheirFolder()
    {
        await clean.ScanCommand.ExecuteAsync(null);

        Review("Android emulators").Rows[0].OpenFolderCommand.Execute(null);

        Assert.Equal([@"C:\Users\alex\.android\avd\Pixel.avd"], shell.Shown);
        Assert.Empty(engine.Cleaned);
    }

    [Fact]
    public async Task ShowAllListsTheRestOfAGroup()
    {
        engine.NextScan = CreateScan(extraBuildFolders: 3);
        await clean.ScanCommand.ExecuteAsync(null);
        CategoryGroupViewModel buildOutput = clean.SafeGroups[0];

        Assert.Equal(3, buildOutput.Rows.Count);
        Assert.Equal("Show all 5 folders", buildOutput.ShowAllText);
        Assert.True(buildOutput.CanShowAll);

        buildOutput.ShowAllCommand.Execute(null);

        Assert.Equal(5, buildOutput.Rows.Count);
        Assert.False(buildOutput.CanShowAll);
    }

    [Fact]
    public async Task DecliningTheConfirmationCleansNothing()
    {
        await clean.ScanCommand.ExecuteAsync(null);
        dialogs.Answer = false;

        await clean.CleanNowCommand.ExecuteAsync(null);

        (string title, string message, string confirmText, string cancelText) = Assert.Single(dialogs.Asked);
        Assert.Equal("Clean 3 items?", title);
        Assert.Equal("Deleted items don't go to the Recycle Bin. Files that are in use are skipped. Frees about 4.5 GB.", message);
        Assert.Equal([("Delete", "Build output, 2 folders", "4.0 GB", false), ("Delete", "NuGet cache, 1 item", "512 MB", false)], Assert.Single(dialogs.Lists).Select(ToTuple));
        Assert.Equal(("Clean now", "Cancel"), (confirmText, cancelText));
        Assert.Empty(engine.Cleaned);
        Assert.Equal(CleanPageState.Results, clean.State);
    }

    [Fact]
    public async Task CleanNowCleansInOneStepAndShowsFreedSpaceAndSkippedItems()
    {
        List<CleanFinishedMessage> announced = [];
        object listener = new object();
        messenger.Register<object, CleanFinishedMessage>(listener, (recipient, message) => announced.Add(message));
        await clean.ScanCommand.ExecuteAsync(null);
        CleanScanResult scanned = engine.NextScan!;
        engine.NextRun = CreateRun(scanned.Plan);
        dialogs.Answer = true;

        await clean.CleanNowCommand.ExecuteAsync(null);

        Assert.Same(scanned, Assert.Single(engine.Cleaned));
        Assert.Equal(CleanPageState.Finished, clean.State);
        Assert.True(clean.IsResultSuccess);
        Assert.Equal("Cleaning finished", clean.ResultTitle);
        Assert.Equal("Freed 3.5 GB from 2 items.", clean.ResultSummary);
        Assert.Equal("1 folder was in use and was left alone. Nothing marked for review was touched.", clean.ResultDetail);
        CategoryGroupViewModel group = Assert.Single(clean.SkippedGroups);
        Assert.Equal("In use by another program", group.Name);
        Assert.False(group.IsExpanded);
        FindingRowViewModel skipped = Assert.Single(group.Rows);
        Assert.Equal("App.Core\\obj", skipped.Name);
        Assert.Equal("In use by another program", skipped.Reason);
        Assert.Equal("1.00 GB", skipped.SizeText);
        Assert.Same(engine.NextRun, Assert.Single(announced).Run);
        Assert.False(clean.CleanNowCommand.CanExecute(null));
        GC.KeepAlive(listener);
    }

    [Fact]
    public async Task QuickTakesTheSafeItemsAndNoReviewItemEvenWhenThePlanOffersThem()
    {
        engine.NextScan = WithReviewItems(CreateScan());

        await clean.ScanCommand.ExecuteAsync(null);

        Assert.Equal(CleanSelectionMode.Quick, clean.Mode);
        Assert.Equal("Quick cleans the safe items only, as listed below.", clean.ModeDescription);
        Assert.Equal("3 items, 4.5 GB", clean.SelectionText);
        Assert.Equal("3 items, 4.5 GB. These are deleted when you press Clean now.", clean.SafeSummaryText);
        Assert.Equal("Quick never touches these. Open a folder to decide for yourself.", clean.ReviewDetailText);
        Assert.DoesNotContain(clean.SafeGroups.SelectMany(group => group.AllRows), row => row.Path.StartsWith(Packages, StringComparison.Ordinal) || row.Path == UnverifiedBin);
        Assert.Equal("Packages your projects use", Review("NuGet packages").CountText);
        Assert.Equal("2 folders without restore files", ReviewBuildOutput().CountText);
        Assert.All(clean.SafeGroups.Concat(clean.ReviewGroups), group => Assert.False(group.ShowTick));

        engine.NextRun = CreateRun(engine.NextScan.Plan);
        dialogs.Answer = true;
        await clean.CleanNowCommand.ExecuteAsync(null);

        Assert.Equal(CleanSelectionMode.Quick, Assert.Single(engine.Selections).Mode);
        Assert.DoesNotContain(Assert.Single(dialogs.Lists), line => line.Text.Contains("NuGet packages", StringComparison.Ordinal) || line.Text.Contains("without restore files", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FullAddsThePackageVersionsNotUsedFor90DaysButNeverBuildOutputWithoutRestoreFiles()
    {
        engine.NextScan = WithReviewItems(CreateScan());
        await clean.ScanCommand.ExecuteAsync(null);

        clean.ModeIndex = 1;

        Assert.Equal(CleanSelectionMode.Full, clean.Mode);
        Assert.Equal("4 items, 5.5 GB", clean.SelectionText);
        Assert.Equal("Packages your projects use. Full deletes 1 version not used in 90 days, 1.0 GB; it downloads again when a project needs it.", Review("NuGet packages").CountText);
        Assert.Equal("2 folders without restore files. Bastion could not confirm they are build output, so Full leaves them; you can tick them yourself in Custom.", ReviewBuildOutput().CountText);

        engine.NextRun = CreateRun(engine.NextScan.Plan);
        dialogs.Answer = true;
        await clean.CleanNowCommand.ExecuteAsync(null);

        Assert.Equal(CleanSelectionMode.Full, Assert.Single(engine.Selections).Mode);
        Assert.Equal("Clean 4 items?", Assert.Single(dialogs.Asked).Title);
        Assert.Contains(("Delete", "NuGet packages not used in 90 days, 1 version", "1.0 GB", false), Assert.Single(dialogs.Lists).Select(ToTuple));
    }

    [Fact]
    public async Task PackageRowsSayWhetherAProjectUsesThemAndOnlyUnusedOldOnesStartTicked()
    {
        engine.NextScan = WithReviewItems(CreateScan());
        await clean.ScanCommand.ExecuteAsync(null);

        CategoryGroupViewModel packages = Review("NuGet packages");

        Assert.DoesNotContain(packages.AllRows, row => row.Path == Packages);
        Assert.Equal(["newtonsoft.json\\12.0.3", "newtonsoft.json\\13.0.3", "serilog\\4.0.0"], packages.AllRows.Select(row => row.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("Not used by your projects; unchanged for 90 days", true), RowState(packages, UnusedVersion));
        Assert.Equal(("Your projects' restore files refer to it", false), RowState(packages, UsedVersion));
        Assert.Equal(("Changed in the last 90 days", false), RowState(packages, RecentVersion));
        Assert.All(packages.AllRows, row => Assert.True(row.CanTick));
    }

    [Fact]
    public async Task CustomCleansExactlyTheTickedRowsAndListsWhatItSkips()
    {
        engine.NextScan = WithReviewItems(CreateScan());
        await clean.ScanCommand.ExecuteAsync(null);

        clean.ModeIndex = 2;

        Assert.True(clean.IsCustom);
        Assert.Equal("Custom cleans exactly what you tick. Protected items can't be ticked.", clean.ModeDescription);
        Assert.Equal("Selected: 4 items, 5.5 GB", clean.SelectionText);
        Assert.All(clean.SafeGroups.Concat(clean.ReviewGroups), group => Assert.True(group.ShowTick));
        Assert.All(clean.SafeGroups.Concat(clean.ReviewGroups).SelectMany(group => group.AllRows), row => Assert.True(row.ShowTick));

        CategoryGroupViewModel nuGetCache = Assert.Single(clean.SafeGroups, group => group.Name == "NuGet cache");
        nuGetCache.IsTicked = false;
        FindingRowViewModel unverified = Assert.Single(ReviewBuildOutput().AllRows, row => row.Path == UnverifiedBin);
        Assert.Equal("No restore files; could not confirm it is build output", unverified.Reason);
        Assert.False(unverified.IsTicked);
        unverified.IsTicked = true;

        Assert.Equal("Selected: 4 items, 7.0 GB", clean.SelectionText);
        Assert.Equal("2 folders without restore files. Bastion could not confirm they are build output; 1 ticked by you, 2.0 GB.", ReviewBuildOutput().CountText);
        Assert.Equal("Packages your projects use. 1 of 3 versions ticked, 1.0 GB.", Review("NuGet packages").CountText);

        engine.NextRun = CreateRun(engine.NextScan.Plan);
        dialogs.Answer = true;
        await clean.CleanNowCommand.ExecuteAsync(null);

        CleanSelection selection = Assert.Single(engine.Selections);
        Assert.Equal(CleanSelectionMode.Custom, selection.Mode);
        Assert.Equal([UnusedVersion, AppCoreObj, AppTestsBin, UnverifiedBin], selection.TickedPaths.Order(StringComparer.Ordinal));
        Assert.Equal(
            [
                ("Delete", "Build output, 2 folders", "4.0 GB", false),
                ("Skip", "NuGet cache: you unticked it", "", true),
                ("Delete", "NuGet package versions you ticked, 1 version", "1.0 GB", false),
                ("Delete", "Build output without restore files, 1 folder", "2.0 GB", false)
            ],
            Assert.Single(dialogs.Lists).Select(ToTuple));
    }

    [Fact]
    public async Task ARowThePlanDoesNotOfferCanNeverBeTicked()
    {
        engine.NextScan = WithReviewItems(CreateScan());
        await clean.ScanCommand.ExecuteAsync(null);
        clean.ModeIndex = 2;

        FindingRowViewModel tracked = Assert.Single(ReviewBuildOutput().AllRows, row => row.Path == TrackedBin);
        CategoryGroupViewModel virtualMachines = Review("Virtual machines");
        virtualMachines.IsTicked = true;

        Assert.False(tracked.CanTick);
        Assert.Equal("Protected: git tracks files in it, so it is never deleted", tracked.Reason);
        Assert.False(virtualMachines.CanTick);
        Assert.False(virtualMachines.IsTickEnabled);
        Assert.False(virtualMachines.IsTicked);
        Assert.False(Review("Android emulators").CanTick);

        ReviewBuildOutput().IsTicked = true;

        Assert.False(tracked.IsTicked);
        Assert.True(ReviewBuildOutput().IsTicked);
        Assert.DoesNotContain(TrackedBin, GetTicked());
    }

    [Fact]
    public async Task AGroupTickShowsWhetherAllSomeOrNoneOfItsRowsAreTicked()
    {
        engine.NextScan = WithReviewItems(CreateScan());
        await clean.ScanCommand.ExecuteAsync(null);
        clean.ModeIndex = 2;
        CategoryGroupViewModel packages = Review("NuGet packages");

        Assert.Null(packages.IsTicked);

        packages.IsTicked = true;
        Assert.True(packages.IsTicked);
        Assert.Equal("Packages your projects use. 3 of 3 versions ticked, 3.0 GB.", packages.CountText);

        packages.IsTicked = false;
        Assert.False(packages.IsTicked);
        Assert.Equal("Selected: 3 items, 4.5 GB", clean.SelectionText);
    }

    [Fact]
    public async Task AGroupTickWritingItsValueBackLeavesItsRowsAsTheyAre()
    {
        engine.NextScan = WithReviewItems(CreateScan());
        await clean.ScanCommand.ExecuteAsync(null);
        clean.ModeIndex = 2;
        CategoryGroupViewModel packages = Review("NuGet packages");
        List<FindingRowViewModel> tickable = packages.AllRows.Where(row => row.CanTick).ToList();
        List<bool> before = tickable.Select(row => row.IsTicked).ToList();

        // The tick box shows "in between" and its two-way binding writes that back, as it
        // does any value it is shown.
        Assert.Null(packages.IsTicked);
        packages.IsTicked = packages.IsTicked;

        Assert.Equal(before, tickable.Select(row => row.IsTicked));
        Assert.Equal("Packages your projects use. 1 of 3 versions ticked, 1.0 GB.", packages.CountText);

        packages.IsTicked = true;
        packages.IsTicked = packages.IsTicked;
        Assert.All(tickable, row => Assert.True(row.IsTicked));
    }

    [Fact]
    public async Task NothingTickedInCustomCannotBeCleaned()
    {
        await clean.ScanCommand.ExecuteAsync(null);
        clean.ModeIndex = 2;

        foreach (CategoryGroupViewModel group in clean.SafeGroups)
            group.IsTicked = false;

        Assert.Equal("Selected: 0 items, 0 GB", clean.SelectionText);
        Assert.False(clean.CleanNowCommand.CanExecute(null));

        clean.ModeIndex = 0;

        Assert.True(clean.CleanNowCommand.CanExecute(null));
    }

    [Fact]
    public async Task CancellingAScanLeavesNoResults()
    {
        engine.HoldScanUntilCancelled = true;

        Task scanning = clean.ScanCommand.ExecuteAsync(null);
        Assert.Equal(CleanPageState.Scanning, clean.State);
        Assert.True(clean.IsScanning);
        Assert.Equal("Scanning your drives", clean.ProgressTitle);
        Assert.Equal("Found so far: 0 GB safe to clean, 0 GB to review", clean.FoundSoFarText);

        clean.ScanCancelCommand.Execute(null);
        await scanning;

        Assert.Equal(CleanPageState.Ready, clean.State);
        Assert.Empty(clean.SafeGroups);
        Assert.False(clean.CleanNowCommand.CanExecute(null));
        Assert.Empty(engine.Cleaned);
    }

    [Fact]
    public async Task AFailedScanSaysWhyAndCleansNothing()
    {
        engine.ScanFailure = new IOException("The drive was removed.");

        await clean.ScanCommand.ExecuteAsync(null);

        Assert.Equal(CleanPageState.Ready, clean.State);
        Assert.True(clean.HasError);
        Assert.Equal("The scan stopped: The drive was removed.", clean.ErrorText);
        Assert.Empty(engine.Cleaned);
    }
    #endregion

    #region Private Methods
    private CategoryGroupViewModel Review(string name)
    {
        return Assert.Single(clean.ReviewGroups, group => group.Name == name);
    }

    private CategoryGroupViewModel ReviewBuildOutput()
    {
        return Assert.Single(clean.ReviewGroups, group => group.Name == "Build output");
    }

    private List<string> GetTicked()
    {
        return clean.SafeGroups.Concat(clean.ReviewGroups).SelectMany(group => group.AllRows).Where(row => row.CanTick && row.IsTicked).Select(row => row.Path).ToList();
    }
    #endregion

    #region Static Methods
    private static (string Reason, bool IsTicked) RowState(CategoryGroupViewModel group, string path)
    {
        FindingRowViewModel row = Assert.Single(group.AllRows, row => row.Path == path);
        return (row.Reason, row.IsTicked);
    }

    private static (string Action, string Text, string SizeText, bool IsSkipped) ToTuple(ConfirmLine line)
    {
        return (line.Action, line.Text, line.SizeText, line.IsSkipped);
    }

    /// <summary>
    /// Adds the plan's review items: three package versions, unused and old, used, and
    /// recent; a folder without restore files the plan offers; and one git tracks, which it
    /// never does.
    /// </summary>
    private static CleanScanResult WithReviewItems(CleanScanResult scan)
    {
        List<StorageFinding> findings =
        [
            .. scan.Report.Findings,
            Finding(StorageCategory.BuildOutput, TrackedBin, Gigabyte / 2, StorageSafety.Review, StorageExplanationKeys.BuildOutputTracked)
        ];
        List<CleanPlanItem> items =
        [
            .. scan.Plan.Items,
            PackageItem(UnusedVersion, true, false),
            PackageItem(UsedVersion, false, true),
            PackageItem(RecentVersion, false, false),
            new CleanPlanItem { Kind = CleanItemKind.UnverifiedBuildOutput, Category = StorageCategory.BuildOutput, Path = UnverifiedBin, AllowedRoot = @"C:\repos\Old", ResolvedAllowedRoot = @"C:\repos\Old", IsFolder = true, SizeOnDisk = 2 * Gigabyte, FileCount = 10 }
        ];
        CleanPlan plan = new CleanPlan { Id = scan.Plan.Id, CreatedAt = scan.Plan.CreatedAt, Items = items, TotalSizeOnDisk = items.Sum(item => item.SizeOnDisk) };
        return new CleanScanResult { Request = scan.Request, Report = new StorageScanReport { Findings = findings }, Plan = plan };
    }

    private static CleanPlanItem PackageItem(string path, bool suggested, bool used)
    {
        string package = Path.GetDirectoryName(path)!;
        return new CleanPlanItem { Kind = CleanItemKind.PackageVersion, Category = StorageCategory.NuGetCache, Path = path, AllowedRoot = package, ResolvedAllowedRoot = package, IsFolder = true, SizeOnDisk = Gigabyte, FileCount = 20, IsSuggested = suggested, IsUsed = used };
    }

    private static CleanScanResult CreateScan(int extraBuildFolders = 0)
    {
        List<StorageFinding> findings =
        [
            Finding(StorageCategory.BuildOutput, AppTestsBin, 3 * Gigabyte, StorageSafety.Safe, StorageExplanationKeys.BuildOutput),
            Finding(StorageCategory.BuildOutput, AppCoreObj, Gigabyte, StorageSafety.Safe, StorageExplanationKeys.BuildOutput),
            Finding(StorageCategory.NuGetCache, HttpCache, Gigabyte / 2, StorageSafety.Safe, StorageExplanationKeys.NuGetHttpCache),
            Finding(StorageCategory.VirtualMachine, VirtualDisk, 56 * Gigabyte, StorageSafety.Review, StorageExplanationKeys.VirtualDisk) with { Facts = new Dictionary<string, string> { ["hypervisor"] = "Hyper-V", ["kind"] = "disk" } },
            Finding(StorageCategory.NuGetCache, @"C:\Users\alex\.nuget\packages", 20 * Gigabyte, StorageSafety.Review, StorageExplanationKeys.NuGetGlobalPackages),
            Finding(StorageCategory.AndroidEmulator, @"C:\Users\alex\.android\avd\Pixel.avd", 10 * Gigabyte, StorageSafety.Review, StorageExplanationKeys.AndroidDevice),
            Finding(StorageCategory.AndroidEmulator, @"C:\Android\system-images\android-34", 5 * Gigabyte, StorageSafety.Review, StorageExplanationKeys.AndroidSystemImage),
            Finding(StorageCategory.BuildOutput, @"C:\repos\Old\bin", 2 * Gigabyte, StorageSafety.Review, StorageExplanationKeys.BuildOutputUnverified),
            Finding(StorageCategory.TemporaryFiles, OtherAccountTemp, Gigabyte, StorageSafety.Safe, StorageExplanationKeys.UserTemp),
            Finding(StorageCategory.ProtectedFolder, InstallerFolder, 30 * Gigabyte, StorageSafety.Protected, StorageExplanationKeys.ProtectedInstaller)
        ];
        List<CleanPlanItem> items =
        [
            BuildItem(AppTestsBin, 3 * Gigabyte),
            BuildItem(AppCoreObj, Gigabyte),
            new CleanPlanItem { Kind = CleanItemKind.CacheEntry, Category = StorageCategory.NuGetCache, Path = HttpCache + @"\abc", AllowedRoot = HttpCache, ResolvedAllowedRoot = HttpCache, SizeOnDisk = Gigabyte / 2, FileCount = 4 }
        ];

        for (int index = 0; index < extraBuildFolders; index++)
            items.Add(BuildItem($@"C:\repos\Extra\Project{index}\bin", Gigabyte / 4));

        StorageScanRequest request = new StorageScanRequest();
        CleanPlan plan = new CleanPlan { Id = "plan", CreatedAt = DateTimeOffset.UtcNow, Items = items, TotalSizeOnDisk = items.Sum(item => item.SizeOnDisk) };
        return new CleanScanResult { Request = request, Report = new StorageScanReport { Findings = findings }, Plan = plan };
    }

    /// <summary>
    /// Adds Windows' and another account's temporary files to the plan. A scan never holds
    /// the component store; it comes from the last measurement.
    /// </summary>
    private static CleanScanResult WithNewCategories(CleanScanResult scan, bool keepPlanItems = true)
    {
        List<StorageFinding> findings =
        [
            .. scan.Report.Findings,
            Finding(StorageCategory.WindowsTemporaryFiles, WindowsTemp, Gigabyte / 20, StorageSafety.Safe, StorageExplanationKeys.WindowsTemp),
            Finding(StorageCategory.OtherUsersTemporaryFiles, BobTemp, Gigabyte / 20, StorageSafety.Safe, StorageExplanationKeys.OtherUserTemp)
        ];
        List<CleanPlanItem> items =
        [
            new CleanPlanItem { Kind = CleanItemKind.TemporaryEntry, Category = StorageCategory.WindowsTemporaryFiles, Path = WindowsTemp + @"\setup.log", AllowedRoot = WindowsTemp, ResolvedAllowedRoot = WindowsTemp, SizeOnDisk = Gigabyte / 20, FileCount = 1_382 },
            new CleanPlanItem { Kind = CleanItemKind.TemporaryEntry, Category = StorageCategory.OtherUsersTemporaryFiles, Path = BobTemp + @"\old", AllowedRoot = BobTemp, ResolvedAllowedRoot = BobTemp, IsFolder = true, SizeOnDisk = Gigabyte / 20, FileCount = 412 }
        ];
        items = keepPlanItems ? [.. scan.Plan.Items, .. items] : [];
        CleanPlan plan = new CleanPlan { Id = scan.Plan.Id, CreatedAt = scan.Plan.CreatedAt, Items = items, TotalSizeOnDisk = items.Sum(item => item.SizeOnDisk) };
        return new CleanScanResult { Request = scan.Request, Report = new StorageScanReport { Findings = findings }, Plan = plan };
    }

    /// <summary>
    /// Reports one step and waits until the page shows the expected text; reports are posted,
    /// so the page sees them a moment later.
    /// </summary>
    private async Task ReportAsync(IProgress<StorageScanProgress> progress, StorageScanProgress report, string expected)
    {
        progress.Report(report);
        Stopwatch waited = Stopwatch.StartNew();

        while (clean.ProgressDetail != expected && waited.Elapsed < TimeSpan.FromSeconds(5))
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Equal(expected, clean.ProgressDetail);
    }

    private static StorageScanProgress Step(StorageCategory category, int completed, int total, List<StorageCategory> running, int completedCategories)
    {
        return new StorageScanProgress { Category = category, Step = new StorageStepProgress { CompletedCount = completed, TotalCount = total }, RunningCategories = running, CompletedCount = completedCategories, TotalCount = 3 };
    }

    private static StorageScanProgress Finished(StorageCategory category, List<StorageCategory> running, int completedCategories)
    {
        return new StorageScanProgress { Category = category, RunningCategories = running, CompletedCount = completedCategories, TotalCount = 3 };
    }

    private static ComponentStoreMeasurement Measurement(long size, DateTimeOffset measuredAt)
    {
        StorageFinding finding = Finding(StorageCategory.ComponentStore, ComponentStore, size, StorageSafety.Safe, StorageExplanationKeys.ComponentStore) with { Action = StorageAction.Compact };
        return new ComponentStoreMeasurement { Finding = finding, MeasuredAt = measuredAt };
    }

    private static StorageFinding VirtualFile(string path, long gigabytes, string hypervisor, string kind, string? machine, string? checkpoint, string? created)
    {
        Dictionary<string, string> facts = new Dictionary<string, string> { ["hypervisor"] = hypervisor, ["kind"] = kind };
        if (machine != null)
            facts["machine"] = machine;
        if (checkpoint != null)
            facts["checkpoint"] = checkpoint;
        if (created != null)
            facts["checkpointCreated"] = created;
        string key = kind == "checkpoint" ? StorageExplanationKeys.VirtualCheckpoint : StorageExplanationKeys.VirtualDisk;
        return Finding(StorageCategory.VirtualMachine, path, gigabytes * Gigabyte, StorageSafety.Review, key) with { Facts = facts };
    }

    private static StorageFinding Finding(StorageCategory category, string path, long size, StorageSafety safety, string explanationKey)
    {
        StorageAction action = safety == StorageSafety.Safe ? StorageAction.Delete : StorageAction.None;
        return new StorageFinding { Category = category, Path = path, SizeOnDisk = size, Safety = safety, ExplanationKey = explanationKey, Action = action };
    }

    private static CleanPlanItem BuildItem(string path, long size)
    {
        string project = Path.GetDirectoryName(path)!;
        return new CleanPlanItem { Kind = CleanItemKind.BuildOutputFolder, Category = StorageCategory.BuildOutput, Path = path, AllowedRoot = project, ResolvedAllowedRoot = project, IsFolder = true, SizeOnDisk = size, FileCount = 10 };
    }

    private static CleanRun CreateRun(CleanPlan plan)
    {
        List<CleanDeletion> deleted =
        [
            new CleanDeletion { Path = AppTestsBin, Kind = CleanItemKind.BuildOutputFolder, Removed = true, BytesFreed = 3 * Gigabyte },
            new CleanDeletion { Path = HttpCache + @"\abc", Kind = CleanItemKind.CacheEntry, Removed = true, BytesFreed = Gigabyte / 2 }
        ];
        List<CleanSkip> skipped = [new CleanSkip { Path = AppCoreObj, Reason = CleanSkipReason.InUse }];
        return new CleanRun { Id = "run", Mode = CleanMode.Apply, Outcome = CleanOutcome.Completed, PlanId = plan.Id, Plan = plan, Deleted = deleted, Skipped = skipped, BytesFreed = 3 * Gigabyte + Gigabyte / 2 };
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
