using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// The cleanup categories beyond temporary files and build output. Windows Update leftovers
/// and Delivery Optimization files are cleaned only by Windows' own handlers, never by
/// deleting their folders; error reports, crash dumps and thumbcache files are safe; the
/// Recycle Bin and browser caches are review items, never taken unless ticked, and a cache
/// is cleaned only while its browser is closed and never beyond its cache folders. Every
/// outside effect goes to a test double: nothing real is emptied, run or scheduled.
/// </summary>
public sealed class CleanCategoriesWorkflowTests : IDisposable
{
    #region Constants
    private const string UpdateDownload = @"Windows\SoftwareDistribution\Download\4f1c\update.cab";
    private const string DeliveryCache = @"Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache\0a1b\part.bin";
    private const string ErrorReport = @"ProgramData\Microsoft\Windows\WER\ReportArchive\AppCrash_contoso.exe_1\Report.wer";
    private const string CrashDump = @"Users\alice\AppData\Local\CrashDumps\fabrikam.exe.4120.dmp";
    private const string ThumbnailCache = @"Users\alice\AppData\Local\Microsoft\Windows\Explorer\thumbcache_256.db";
    private const string IconCache = @"Users\alice\AppData\Local\Microsoft\Windows\Explorer\iconcache_16.db";
    private const string EdgeProfile = @"Users\alice\AppData\Local\Microsoft\Edge\User Data\Default";
    private const string FirefoxProfile = @"Users\alice\AppData\Local\Mozilla\Firefox\Profiles\northwind.default";
    #endregion

    #region Fields
    private readonly CleaningFixture fixture = new CleaningFixture();
    #endregion

    #region Public Methods
    [Fact]
    public async Task QuickRunsWindowsOwnCleanupAndDeletesReportsDumpsAndThumbnailsOnlyAsync()
    {
        CreateSafeCategories();
        using StringAgentConsole console = new StringAgentConsole();
        using IHost host = fixture.BuildHost([], console);
        ICleaningEngine engine = host.Services.GetRequiredService<ICleaningEngine>();
        CleanScanResult scan = await engine.ScanAsync(null, TestContext.Current.CancellationToken);

        Assert.Contains(scan.Plan.Items, item => item.Kind == CleanItemKind.WindowsCleanupHandler && item.Category == StorageCategory.WindowsUpdateLeftovers);
        Assert.Contains(scan.Plan.Items, item => item.Kind == CleanItemKind.WindowsCleanupHandler && item.Category == StorageCategory.DeliveryOptimizationFiles);
        Assert.Empty(fixture.Machine.WindowsCleanupRunner.Handlers);

        CleanRun run = await engine.CleanAsync(scan, null, CleanSelection.Quick, TestContext.Current.CancellationToken);

        Assert.Equal(CleanOutcome.Completed, run.Outcome);
        Assert.Equal([CleanRules.DeliveryOptimizationHandler, CleanRules.UpdateCleanupHandler], fixture.Machine.WindowsCleanupRunner.Handlers.Order(StringComparer.Ordinal));
        Assert.True(File.Exists(fixture.Folder.PathOf(UpdateDownload)));
        Assert.True(File.Exists(fixture.Folder.PathOf(DeliveryCache)));
        Assert.False(File.Exists(fixture.Folder.PathOf(ErrorReport)));
        Assert.False(File.Exists(fixture.Folder.PathOf(CrashDump)));
        Assert.False(File.Exists(fixture.Folder.PathOf(ThumbnailCache)));
        Assert.True(File.Exists(fixture.Folder.PathOf(IconCache)));
        Assert.True(Directory.Exists(fixture.Folder.PathOf(@"ProgramData\Microsoft\Windows\WER\ReportArchive")));
    }

    [Fact]
    public async Task TheRecycleBinAndBrowserCachesAreNeverTakenUnlessTickedAsync()
    {
        CreateBrowserProfiles();
        fixture.Machine.RecycleBin.Usage = new RecycleBinUsage { Size = 40_000, ItemCount = 3 };
        HashSet<string> before = fixture.ListFiles();
        using StringAgentConsole console = new StringAgentConsole();
        using IHost host = fixture.BuildHost([], console);
        ICleaningEngine engine = host.Services.GetRequiredService<ICleaningEngine>();
        CleanScanResult scan = await engine.ScanAsync(null, TestContext.Current.CancellationToken);

        StorageFinding bin = Assert.Single(scan.Report.Findings, finding => finding.Category == StorageCategory.RecycleBin);
        Assert.Equal((StorageSafety.Review, 40_000L), (bin.Safety, bin.SizeOnDisk));
        Assert.Contains(scan.Plan.Items, item => item.Kind == CleanItemKind.RecycleBinContents && !item.IsSuggested);
        Assert.Equal(4, scan.Plan.Items.Count(item => item.Kind == CleanItemKind.BrowserCacheFolder && !item.IsSuggested));

        await engine.CleanAsync(scan, null, CleanSelection.Full, TestContext.Current.CancellationToken);

        Assert.Equal(0, fixture.Machine.RecycleBin.EmptyCount);
        Assert.Subset(fixture.ListFiles(), before.Where(path => path.Contains(@"\Edge\", StringComparison.OrdinalIgnoreCase) || path.Contains(@"\Firefox\", StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TickingABrowserCacheDeletesOnlyItsCacheFoldersAndTheBinIsEmptiedThroughWindowsAsync()
    {
        CreateBrowserProfiles();
        fixture.Machine.RecycleBin.Usage = new RecycleBinUsage { Size = 40_000, ItemCount = 3 };
        using StringAgentConsole console = new StringAgentConsole();
        using IHost host = fixture.BuildHost([], console);
        ICleaningEngine engine = host.Services.GetRequiredService<ICleaningEngine>();
        CleanScanResult scan = await engine.ScanAsync(null, TestContext.Current.CancellationToken);
        List<string> ticked = scan.Plan.Items.Where(item => item.Kind is CleanItemKind.BrowserCacheFolder or CleanItemKind.RecycleBinContents).Select(item => item.Path).ToList();

        CleanRun run = await engine.CleanAsync(scan, null, CleanSelection.Custom(ticked), TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.Machine.RecycleBin.EmptyCount);
        Assert.False(Directory.Exists(fixture.Folder.PathOf($@"{EdgeProfile}\Cache")));
        Assert.False(Directory.Exists(fixture.Folder.PathOf($@"{EdgeProfile}\Code Cache")));
        Assert.False(Directory.Exists(fixture.Folder.PathOf($@"{FirefoxProfile}\cache2")));
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{EdgeProfile}\Network\Cookies")));
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{EdgeProfile}\History")));
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{EdgeProfile}\Login Data")));
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{EdgeProfile}\Local Storage\leveldb\000003.log")));
        Assert.True(File.Exists(fixture.Folder.PathOf($@"{FirefoxProfile}\cookies.sqlite")));
        Assert.Contains(run.Deleted, deletion => deletion.Kind == CleanItemKind.RecycleBinContents && deletion.BytesFreed == 40_000);
    }

    [Fact]
    public async Task AnOpenBrowsersCacheIsNotOfferedAndIsSkippedWhenItOpensBeforeTheCleanAsync()
    {
        CreateBrowserProfiles();
        fixture.Machine.RunningProcesses.Running.Add("firefox");
        using StringAgentConsole console = new StringAgentConsole();
        using IHost host = fixture.BuildHost([], console);
        ICleaningEngine engine = host.Services.GetRequiredService<ICleaningEngine>();
        CleanScanResult scan = await engine.ScanAsync(null, TestContext.Current.CancellationToken);

        StorageFinding firefox = Assert.Single(scan.Report.Findings, finding => finding.Category == StorageCategory.BrowserCache && finding.Path.Contains("Firefox", StringComparison.Ordinal));
        Assert.Equal((StorageAction.None, StorageExplanationKeys.BrowserCacheBrowserOpen), (firefox.Action, firefox.ExplanationKey));
        Assert.DoesNotContain(scan.Plan.Items, item => item.Path.Contains("Firefox", StringComparison.Ordinal));

        fixture.Machine.RunningProcesses.Running.Add("msedge");
        List<string> ticked = scan.Plan.Items.Where(item => item.Kind == CleanItemKind.BrowserCacheFolder).Select(item => item.Path).ToList();
        CleanRun run = await engine.CleanAsync(scan, null, CleanSelection.Custom(ticked), TestContext.Current.CancellationToken);

        Assert.True(Directory.Exists(fixture.Folder.PathOf($@"{EdgeProfile}\Cache")));
        Assert.True(Directory.Exists(fixture.Folder.PathOf($@"{FirefoxProfile}\cache2")));
        Assert.All(run.Skipped, skip => Assert.Equal(CleanSkipReason.InUse, skip.Reason));
        Assert.Contains(run.Skipped, skip => skip.Detail == "Close Microsoft Edge to clean its cache.");
    }
    #endregion

    #region Private Methods
    private void CreateSafeCategories()
    {
        fixture.Folder.CreateFile(UpdateDownload, 30_000);
        fixture.Folder.CreateFile(DeliveryCache, 20_000);
        fixture.Folder.CreateFile(ErrorReport, 8_000);
        fixture.Folder.CreateFile(CrashDump, 12_000);
        fixture.Folder.CreateFile(ThumbnailCache, 16_000);
        fixture.Folder.CreateFile(IconCache, 4_000);
    }

    private void CreateBrowserProfiles()
    {
        fixture.Folder.CreateFile($@"{EdgeProfile}\Cache\Cache_Data\data_0", 9_000);
        fixture.Folder.CreateFile($@"{EdgeProfile}\Code Cache\js\index", 3_000);
        fixture.Folder.CreateFile($@"{EdgeProfile}\GPUCache\data_1", 2_000);
        fixture.Folder.CreateFile($@"{EdgeProfile}\Network\Cookies", 1_000);
        fixture.Folder.CreateFile($@"{EdgeProfile}\History", 1_000);
        fixture.Folder.CreateFile($@"{EdgeProfile}\Login Data", 1_000);
        fixture.Folder.CreateFile($@"{EdgeProfile}\Local Storage\leveldb\000003.log", 1_000);
        fixture.Folder.CreateFile($@"{FirefoxProfile}\cache2\entries\0A1B", 6_000);
        fixture.Folder.CreateFile($@"{FirefoxProfile}\cookies.sqlite", 1_000);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)fixture).Dispose();
    }
    #endregion
}
