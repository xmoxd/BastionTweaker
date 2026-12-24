using System.Diagnostics;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Storage;
using Bastion.Windows.Storage.Detectors;

namespace Bastion.Tests.Storage;

/// <summary>
/// Cancel stops a scan within a second: while build output searches for projects, while it
/// measures folders, while git is running, and even when a detector ignores the request.
/// </summary>
[Collection(TimingGroup.Name)]
public sealed class StorageScanCancelWorkflowTests : IDisposable
{
    #region Constants
    private const string SearchPhase = "search";
    private const string MeasurePhase = "measure";
    #endregion

    #region Static Fields
    private static readonly TimeSpan longestStop = TimeSpan.FromSeconds(1);
    #endregion

    #region Fields
    private readonly MachineFixture machine = new MachineFixture();
    #endregion

    #region Public Methods
    [Theory]
    [InlineData(SearchPhase)]
    [InlineData(MeasurePhase)]
    public async Task CancellingWhileBuildOutputIsCheckedStopsTheScanWithinASecondAsync(string phase)
    {
        Func<StorageStepProgress, bool> isPhase = phase == SearchPhase ? step => step.TotalCount == 0 : step => step.TotalCount > 0 && step.CompletedCount == 0;
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Stopwatch sinceCancel = new Stopwatch();
        CancellingProgress progress = new CancellingProgress(report => report.Category == StorageCategory.BuildOutput && report.Step != null && isPhase(report.Step), () => Cancel(cancellation, sinceCancel));
        StorageScanner scanner = CreateScanner(CreateBuildOutputDetector(new HangingProcessRunner()));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scanner.ScanAsync(new StorageScanRequest(), progress, cancellation.Token));

        Assert.True(progress.HasCancelled);
        Assert.True(sinceCancel.Elapsed < longestStop, $"Stopped {sinceCancel.Elapsed.TotalSeconds:0.00} s after Cancel.");
    }

    [Fact]
    public async Task CancellingWhileGitRunsStopsTheScanWithinASecondAsync()
    {
        // A .git folder puts the build folders in a repository, so git is asked about them.
        machine.Folder.CreateFolder(@"Users\alice\source\.git");
        HangingProcessRunner git = new HangingProcessRunner();
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Stopwatch sinceCancel = new Stopwatch();
        git.Started += (_, _) => Cancel(cancellation, sinceCancel);
        StorageScanner scanner = CreateScanner(CreateBuildOutputDetector(git));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scanner.ScanAsync(new StorageScanRequest(), null, cancellation.Token));

        Assert.Equal(1, git.StartCount);
        Assert.True(sinceCancel.Elapsed < longestStop, $"Stopped {sinceCancel.Elapsed.TotalSeconds:0.00} s after Cancel.");
    }

    [Fact]
    public async Task ADetectorThatIgnoresCancelDoesNotHoldTheScanAsync()
    {
        StorageScanner scanner = CreateScanner(new StallingStorageDetector(StorageCategory.GameInstall));
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Task<StorageScanReport> scan = scanner.ScanAsync(new StorageScanRequest(), null, cancellation.Token);
        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
        Assert.False(scan.IsCompleted);
        Stopwatch sinceCancel = Stopwatch.StartNew();

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan);
        Assert.True(sinceCancel.Elapsed < longestStop, $"Stopped {sinceCancel.Elapsed.TotalSeconds:0.00} s after Cancel.");
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// A scan of every real detector, with the given one in place of its category's.
    /// </summary>
    private StorageScanner CreateScanner(IStorageDetector replacement)
    {
        List<IStorageDetector> detectors = [replacement, .. machine.CreateDetectors(null).Where(detector => detector.Category != replacement.Category)];
        return new StorageScanner(detectors, new FixedLocationsProvider(machine.Locations), new FixedElevationService(true));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion

    #region Static Methods
    private static BuildOutputDetector CreateBuildOutputDetector(HangingProcessRunner git)
    {
        DiskMap diskMap = new DiskMap();
        return new BuildOutputDetector(diskMap, new FolderMeasurer(diskMap), MachineFixture.CreateGitRepository(git));
    }

    /// <summary>
    /// Presses Cancel from another thread, as the page does, and starts timing.
    /// </summary>
    private static void Cancel(CancellationTokenSource cancellation, Stopwatch sinceCancel)
    {
        sinceCancel.Start();
        _ = Task.Run(cancellation.Cancel);
    }
    #endregion

    /// <summary>
    /// Presses Cancel the first time a report matches.
    /// </summary>
    private sealed class CancellingProgress : IProgress<StorageScanProgress>
    {
        #region Fields
        private readonly Func<StorageScanProgress, bool> when;
        private readonly Action cancel;
        private int cancelled;
        #endregion

        #region Properties
        public bool HasCancelled
        {
            get
            {
                return Volatile.Read(ref cancelled) == 1;
            }
        }
        #endregion

        public CancellingProgress(Func<StorageScanProgress, bool> when, Action cancel)
        {
            this.when = when;
            this.cancel = cancel;
        }

        #region Public Methods
        public void Report(StorageScanProgress value)
        {
            if (when(value) && Interlocked.Exchange(ref cancelled, 1) == 0)
                cancel();
        }
        #endregion
    }
}
