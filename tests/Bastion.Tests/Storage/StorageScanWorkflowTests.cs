using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Storage;

/// <summary>
/// The whole storage scan, with every real detector pointed at a pretend machine in a
/// temporary folder: what each category finds, how the protected-folder rule treats any
/// finding, and how failures become issues. The component store is analysed only when the
/// request asks for it.
/// </summary>
public sealed class StorageScanWorkflowTests : IDisposable
{
    #region Constants
    private const long Gibibyte = 1024L * 1024 * 1024;
    private const int OutsideFileSize = 1024 * 1024;
    #endregion

    #region Fields
    private readonly MachineFixture machine = new MachineFixture();
    #endregion

    #region Public Methods
    [Fact]
    public async Task ScanningTheMachineReportsEveryCategoryWithTotalsAsync()
    {
        StorageScanReport report = await ScanAsync(machine.CreateDetectors(null));

        Assert.Empty(report.Issues);
        Assert.Equal(Enum.GetValues<StorageCategory>(), report.Totals.Select(total => total.Category));

        foreach (StorageCategoryTotal total in report.Totals)
        {
            List<StorageFinding> findings = FindingsOf(report, total.Category);
            Assert.Equal(findings.Count, total.FindingCount);
            Assert.Equal(findings.Sum(finding => finding.SizeOnDisk), total.SizeOnDisk);
            Assert.Equal(findings.Sum(finding => finding.LogicalSize), total.LogicalSize);
            Assert.Equal(total.SizeOnDisk, total.SafeSizeOnDisk + total.ReviewSizeOnDisk + total.ProtectedSizeOnDisk);
        }

        AssertNuGet(report);
        AssertBuildOutput(report);
        AssertAndroid(report);
        AssertDeveloperKits(report);
        AssertTemporaryFiles(report);
        AssertComponentStore(report);
        AssertSystemFiles(report);
        AssertVirtualMachines(report);
        AssertGames(report);
        AssertProtectedFolders(report);
    }

    [Fact]
    public async Task JunctionsInsideScannedFoldersAreNeverFollowedAsync()
    {
        StorageScanReport report = await ScanAsync(machine.CreateDetectors(null));

        StorageFinding temp = Assert.Single(FindingsOf(report, StorageCategory.TemporaryFiles), finding => finding.Facts.ContainsKey("user"));
        Assert.True(temp.LogicalSize < OutsideFileSize, $"The temporary folder counted {temp.LogicalSize} bytes, so the junction inside it was followed.");
        Assert.DoesNotContain(report.Findings, finding => finding.Path.StartsWith(machine.Folder.PathOf(@"Users\alice\source\Linked"), StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(report.Findings, finding => StoragePath.IsSameOrInside(finding.Path, machine.JunctionTarget));
    }

    [Fact]
    public async Task AProtectedFolderIsNeverGivenADeleteActionAsync()
    {
        ScriptedStorageDetector careless = new ScriptedStorageDetector(StorageCategory.TemporaryFiles, locations =>
        [
            CreateFinding(Path.Join(locations.WindowsDirectory, "Installer"), StorageAction.Delete),
            CreateFinding(Path.Join(locations.WindowsDirectory, @"WinSxS\amd64_component_1"), StorageAction.Delete),
            CreateFinding(locations.ProgramData, StorageAction.Delete),
            CreateFinding(Path.Join(locations.ProgramData, @"Package Cache\{0000-1111}"), StorageAction.Move),
            CreateFinding(Path.Join(locations.WindowsDirectory, "WinSxS"), StorageAction.Compact),
            CreateFinding(Path.Join(locations.WindowsDirectory, "Temp"), StorageAction.Delete)
        ]);
        List<IStorageDetector> detectors = [careless, .. machine.CreateDetectors(null).Where(detector => detector.Category != StorageCategory.TemporaryFiles)];
        ProtectedStoragePolicy policy = new ProtectedStoragePolicy(machine.Locations);

        StorageScanReport report = await ScanAsync(detectors);

        List<StorageFinding> touchingProtected = report.Findings.Where(finding => policy.FindOverlap(finding.Path) != null).ToList();
        Assert.Equal(9, touchingProtected.Count);
        Assert.DoesNotContain(touchingProtected, finding => finding.Action == StorageAction.Delete || finding.Action == StorageAction.Move);

        List<StorageFinding> blocked = FindingsOf(report, StorageCategory.TemporaryFiles).Where(finding => finding.Safety == StorageSafety.Protected).ToList();
        Assert.Equal(5, blocked.Count);
        Assert.All(blocked, finding => Assert.Equal(StorageAction.None, finding.Action));
        Assert.All(blocked, finding => Assert.Equal(StorageExplanationKeys.ProtectedOverlap, finding.ExplanationKey));
        Assert.All(blocked, finding => Assert.True(finding.Facts.ContainsKey("protectedFolder")));

        Assert.All(FindingsOf(report, StorageCategory.ProtectedFolder), finding =>
        {
            Assert.Equal(StorageSafety.Protected, finding.Safety);
            Assert.Equal(StorageAction.None, finding.Action);
        });

        StorageFinding windowsTemp = Assert.Single(FindingsOf(report, StorageCategory.TemporaryFiles), finding => finding.Path.EndsWith(@"Windows\Temp", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(StorageAction.Delete, windowsTemp.Action);
        Assert.Equal(StorageAction.Compact, Assert.Single(FindingsOf(report, StorageCategory.ComponentStore)).Action);
    }

    [Fact]
    public async Task WithoutElevationTheComponentStoreBecomesAnIssueAsync()
    {
        RecordedProcessRunner dism = new RecordedProcessRunner(740, DismSamples.ElevationRequired);

        StorageScanReport report = await ScanAsync(machine.CreateDetectors(dism));

        Assert.Equal(["dism.exe"], dism.StartedPrograms);
        Assert.Empty(FindingsOf(report, StorageCategory.ComponentStore));
        StorageScanIssue issue = Assert.Single(report.Issues);
        Assert.Equal(StorageCategory.ComponentStore, issue.Category);
        Assert.Contains("administrator", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOrdinaryScanNeverRunsTheComponentStoreAnalysisAsync()
    {
        RecordedProcessRunner dism = new RecordedProcessRunner(0, DismSamples.AnalyzeComponentStore);
        List<IStorageDetector> detectors = machine.CreateDetectors(dism);
        CollectingProgress<StorageScanProgress> progress = new CollectingProgress<StorageScanProgress>();
        StorageScanner scanner = new StorageScanner(detectors, new FixedLocationsProvider(machine.Locations), new FixedElevationService(true));

        StorageScanReport report = await scanner.ScanAsync(new StorageScanRequest(), progress, TestContext.Current.CancellationToken);

        Assert.Empty(dism.StartedPrograms);
        Assert.Empty(FindingsOf(report, StorageCategory.ComponentStore));
        Assert.DoesNotContain(report.Totals, total => total.Category == StorageCategory.ComponentStore);
        Assert.Empty(report.Issues);
        Assert.Equal(detectors.Count - 1, progress.Reports.Max(step => step.TotalCount));
    }

    [Fact]
    public async Task AnUnreadableTemporaryFolderAndAFailingDetectorBecomeIssuesAsync()
    {
        machine.Folder.DenyListing(@"Users\alice\AppData\Local\Temp");
        ScriptedStorageDetector broken = new ScriptedStorageDetector(StorageCategory.GameInstall, _ => throw new InvalidOperationException("simulated failure"));
        List<IStorageDetector> detectors = [broken, .. machine.CreateDetectors(null).Where(detector => detector.Category != StorageCategory.GameInstall)];
        CollectingProgress<StorageScanProgress> progress = new CollectingProgress<StorageScanProgress>();

        StorageScanReport report = await new StorageScanner(detectors, new FixedLocationsProvider(machine.Locations), new FixedElevationService(false)).ScanAsync(new StorageScanRequest { MeasureComponentStore = true }, progress, TestContext.Current.CancellationToken);

        Assert.Contains(report.Issues, issue => issue.Category == StorageCategory.TemporaryFiles && issue.Message.Contains(@"alice\AppData\Local\Temp", StringComparison.Ordinal));
        Assert.Contains(report.Issues, issue => issue.Category == StorageCategory.GameInstall && issue.Message.Contains("simulated failure", StringComparison.Ordinal));
        Assert.DoesNotContain(FindingsOf(report, StorageCategory.TemporaryFiles), finding => finding.Facts.ContainsKey("user"));
        Assert.Equal(detectors.Count, progress.Reports.Count(step => step.Step == null));
        Assert.Equal(detectors.Count, progress.Reports.Max(report => report.CompletedCount));
        Assert.False(report.IsElevated);
    }

    [Fact]
    public async Task ProgressNamesWhatIsStillRunningAndCountsTheBuildFoldersAsync()
    {
        List<IStorageDetector> detectors = machine.CreateDetectors(null);
        CollectingProgress<StorageScanProgress> progress = new CollectingProgress<StorageScanProgress>();
        StorageScanner scanner = new StorageScanner(detectors, new FixedLocationsProvider(machine.Locations), new FixedElevationService(true));

        StorageScanReport report = await scanner.ScanAsync(new StorageScanRequest(), progress, TestContext.Current.CancellationToken);

        List<StorageScanProgress> reports = progress.Reports.ToList();
        int total = detectors.Count - 1;
        Assert.All(reports, step =>
        {
            Assert.Equal(total, step.TotalCount);
            Assert.Equal(total - step.CompletedCount, step.RunningCategories.Count);
            Assert.DoesNotContain(StorageCategory.ComponentStore, step.RunningCategories);
        });

        List<StorageScanProgress> finished = reports.Where(step => step.Step == null).ToList();
        Assert.Equal(Enumerable.Range(1, total), finished.Select(step => step.CompletedCount));
        Assert.All(finished, step => Assert.DoesNotContain(step.Category, step.RunningCategories));
        Assert.Empty(finished[^1].RunningCategories);

        // Build output says when its search starts, then counts every folder it measures,
        // including one that turns out to be a link and is never reported.
        List<StorageStepProgress> buildSteps = reports.Where(step => step.Category == StorageCategory.BuildOutput && step.Step != null).Select(step => step.Step!).ToList();
        int folderCount = buildSteps[^1].TotalCount;
        Assert.Equal((0, 0), (buildSteps[0].CompletedCount, buildSteps[0].TotalCount));
        Assert.Equal(Enumerable.Range(0, folderCount + 1), buildSteps.Skip(1).Select(step => step.CompletedCount));
        Assert.All(buildSteps.Skip(1), step => Assert.Equal(folderCount, step.TotalCount));
        Assert.Equal(folderCount - 1, FindingsOf(report, StorageCategory.BuildOutput).Count);
        Assert.All(reports.Where(step => step.Step != null), step => Assert.Contains(step.Category, step.RunningCategories));
    }
    #endregion

    #region Private Methods
    private async Task<StorageScanReport> ScanAsync(List<IStorageDetector> detectors)
    {
        StorageScanner scanner = new StorageScanner(detectors, new FixedLocationsProvider(machine.Locations), new FixedElevationService(true));
        return await scanner.ScanAsync(new StorageScanRequest { MeasureComponentStore = true }, null, TestContext.Current.CancellationToken);
    }


    private void AssertBuildOutput(StorageScanReport report)
    {
        List<string> paths = FindingsOf(report, StorageCategory.BuildOutput).Select(finding => finding.Path).ToList();
        string source = Path.Join(machine.ProfilePath, "source");
        Assert.Equal([Path.Join(source, @"App\bin"), Path.Join(source, @"App\obj"), Path.Join(source, @"Lib\obj")], paths.Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(FindingsOf(report, StorageCategory.BuildOutput), finding => Assert.Equal(StorageSafety.Safe, finding.Safety));
        Assert.Equal("App.csproj", Assert.Single(FindingsOf(report, StorageCategory.BuildOutput), finding => finding.Path.EndsWith(@"App\bin", StringComparison.Ordinal)).Facts["project"]);
    }

    #endregion

    #region Static Methods
    private static void AssertNuGet(StorageScanReport report)
    {
        List<StorageFinding> findings = FindingsOf(report, StorageCategory.NuGetCache);
        Assert.Equal(2, findings.Count);
        StorageFinding packages = Assert.Single(findings, finding => finding.ExplanationKey == StorageExplanationKeys.NuGetGlobalPackages);
        Assert.Equal(StorageSafety.Review, packages.Safety);
        Assert.Equal(50_000, packages.LogicalSize);
        StorageFinding cache = Assert.Single(findings, finding => finding.ExplanationKey == StorageExplanationKeys.NuGetHttpCache);
        Assert.Equal(StorageSafety.Safe, cache.Safety);
        Assert.All(findings, finding => Assert.Equal(StorageAction.Delete, finding.Action));
    }


    private static void AssertAndroid(StorageScanReport report)
    {
        List<StorageFinding> findings = FindingsOf(report, StorageCategory.AndroidEmulator);
        Assert.Equal(3, findings.Count);
        Assert.All(findings, finding => Assert.Equal(StorageAction.None, finding.Action));

        StorageFinding device = Assert.Single(findings, finding => finding.ExplanationKey == StorageExplanationKeys.AndroidDevice);
        Assert.Equal("Pixel 8", device.Facts["name"]);
        Assert.Equal(MachineFixture.DeviceLastUsed, device.LastUsed);

        StorageFinding usedImage = Assert.Single(findings, finding => finding.Path.Contains("android-34", StringComparison.Ordinal));
        Assert.Equal(MachineFixture.DeviceLastUsed, usedImage.LastUsed);
        Assert.Equal("1", usedImage.Facts["deviceCount"]);

        StorageFinding unusedImage = Assert.Single(findings, finding => finding.Path.Contains("android-33", StringComparison.Ordinal));
        Assert.Null(unusedImage.LastUsed);
        Assert.Equal("0", unusedImage.Facts["deviceCount"]);
    }


    private static void AssertDeveloperKits(StorageScanReport report)
    {
        List<StorageFinding> findings = FindingsOf(report, StorageCategory.DeveloperKit);
        List<string> versions = findings.Select(finding => $"{finding.Facts["kind"]} {finding.Facts["name"]} {finding.Facts["version"]}").Order(StringComparer.Ordinal).ToList();

        Assert.Equal(
        [
            "dotnetPack Microsoft.Android.Sdk.Windows 35.0.1",
            "dotnetSdk .NET SDK 10.0.100",
            "dotnetSdk .NET SDK 9.0.100",
            "windowsKit Include 10.0.22621.0",
            "windowsKit Lib 10.0.22621.0"
        ], versions);
        Assert.Equal("10.0.200-preview.1.25001.1", Assert.Single(findings, finding => finding.Facts["version"] == "9.0.100").Facts["newestVersion"]);
        Assert.All(findings, finding => Assert.Equal(StorageAction.None, finding.Action));
    }


    private static void AssertTemporaryFiles(StorageScanReport report)
    {
        StorageFinding user = Assert.Single(FindingsOf(report, StorageCategory.TemporaryFiles));
        Assert.Equal(StorageExplanationKeys.UserTemp, user.ExplanationKey);
        Assert.Equal(MachineFixture.UserName, user.Facts["user"]);
        Assert.Equal(4_000, user.LogicalSize);
        StorageFinding windows = Assert.Single(FindingsOf(report, StorageCategory.WindowsTemporaryFiles));
        Assert.Equal((StorageExplanationKeys.WindowsTemp, 3_000L, StorageSafety.Safe, StorageAction.Delete), (windows.ExplanationKey, windows.LogicalSize, windows.Safety, windows.Action));
        Assert.Empty(FindingsOf(report, StorageCategory.OtherUsersTemporaryFiles));
    }


    private static void AssertComponentStore(StorageScanReport report)
    {
        StorageFinding finding = Assert.Single(FindingsOf(report, StorageCategory.ComponentStore));
        Assert.Equal((long)Math.Round(12.85m * Gibibyte), finding.SizeOnDisk);
        Assert.Equal(((long)Math.Round(21.42m * Gibibyte)).ToString(System.Globalization.CultureInfo.InvariantCulture), finding.Facts["actualSize"]);
        Assert.Equal("46", finding.Facts["reclaimablePackages"]);
        Assert.Equal("true", finding.Facts["cleanupRecommended"]);
        Assert.Equal((StorageSafety.Safe, StorageAction.Compact), (finding.Safety, finding.Action));
        Assert.EndsWith(@"Windows\WinSxS", finding.Path, StringComparison.Ordinal);
    }


    private static void AssertSystemFiles(StorageScanReport report)
    {
        List<StorageFinding> findings = FindingsOf(report, StorageCategory.SystemFile);
        StorageFinding pageFile = Assert.Single(findings, finding => finding.ExplanationKey == StorageExplanationKeys.PageFile);
        Assert.Equal(MachineFixture.PageFileConfiguredSize, pageFile.LogicalSize);
        Assert.Equal("4096", pageFile.Facts["currentUsage"]);
        Assert.Equal("8192", pageFile.Facts["peakUsage"]);

        StorageFinding hibernation = Assert.Single(findings, finding => finding.ExplanationKey == StorageExplanationKeys.HibernationFile);
        Assert.Equal("false", hibernation.Facts["hibernationEnabled"]);
        Assert.Equal("true", hibernation.Facts["inUse"]);
        Assert.All(findings, finding => Assert.Equal(StorageAction.SettingsChange, finding.Action));
    }


    private static void AssertVirtualMachines(StorageScanReport report)
    {
        List<string> files = FindingsOf(report, StorageCategory.VirtualMachine)
            .Select(finding => $"{finding.Facts["hypervisor"]} {finding.Facts["kind"]} {Path.GetFileName(finding.Path)} {finding.Action}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
        [
            "Hyper-V checkpoint Lab_6F1C2D3E.avhdx None",
            "Hyper-V disk Lab.vhdx Move",
            "VMware checkpoint Dev-000001.vmdk None",
            "VMware checkpoint Dev-Snapshot1.vmsn None",
            "VMware disk Dev.vmdk Move"
        ], files);

        StorageFinding checkpoint = Assert.Single(FindingsOf(report, StorageCategory.VirtualMachine), finding => finding.Path.EndsWith("Lab_6F1C2D3E.avhdx", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Lab", checkpoint.Facts["machine"]);
        Assert.Equal("Before update", checkpoint.Facts["checkpoint"]);
    }


    private static void AssertGames(StorageScanReport report)
    {
        List<string> games = FindingsOf(report, StorageCategory.GameInstall).Select(finding => $"{finding.Facts["source"]} {finding.Facts["name"]}").Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["Epic Games Epic Game", "Steam Big Game", "Xbox Racing"], games);
        Assert.All(FindingsOf(report, StorageCategory.GameInstall), finding => Assert.Equal(StorageAction.Move, finding.Action));
    }


    private static void AssertProtectedFolders(StorageScanReport report)
    {
        List<StorageFinding> findings = FindingsOf(report, StorageCategory.ProtectedFolder);
        Assert.Equal(3, findings.Count);
        Assert.Equal(
            [StorageExplanationKeys.ProtectedComponentStore, StorageExplanationKeys.ProtectedInstaller, StorageExplanationKeys.ProtectedPackageCache],
            findings.Select(finding => finding.ExplanationKey).Order(StringComparer.Ordinal));
        Assert.All(findings, finding => Assert.True(finding.SizeOnDisk > 0));
    }

    private static List<StorageFinding> FindingsOf(StorageScanReport report, StorageCategory category)
    {
        return report.Findings.Where(finding => finding.Category == category).ToList();
    }

    private static StorageFinding CreateFinding(string path, StorageAction action)
    {
        return new StorageFinding
        {
            Category = StorageCategory.TemporaryFiles,
            Path = path,
            SizeOnDisk = 1,
            Safety = StorageSafety.Safe,
            ExplanationKey = StorageExplanationKeys.WindowsTemp,
            Action = action
        };
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion
}
