using System.Diagnostics;
using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Unlock;
using Microsoft.Win32.SafeHandles;

namespace Bastion.Tests.Windows;

/// <summary>
/// The real holder finder and its helper process (Bastion.Agent --find-holders), on files
/// this test makes and holds itself: only reading, nothing is closed or ended. Stand-in
/// helpers that go silent, never finish or quit early show that every lookup ends within its
/// time limits. They measure time and start real helper processes, so they run on their
/// own and not next to the rest of the suite.
/// </summary>
[Collection(TimingGroup.Name)]
public sealed class HolderFinderWorkflowTests
{
    #region Constants
    private const uint ListDirectory = 0x0001;
    private const uint BackupSemantics = 0x02000000;
    private const uint NotifyFileName = 0x0001;
    #endregion

    #region Public Methods
    [Fact]
    public async Task AFileThisProcessHoldsOpenIsFoundWithThisProcessAsItsHolderAsync()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string path = folder.WriteText("held.txt", "held");
        using FileStream held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        HolderSearch search = await new WindowsHolderFinder().FindAsync(path, false, TestContext.Current.CancellationToken);

        try
        {
            Assert.Equal(HolderSearchStatus.Complete, search.Status);
            IHeldProcess own = Assert.Single(search.Holders, holder => holder.ProcessId == Environment.ProcessId);
            Assert.True(own.IsSameProcess());
            Assert.Equal(Environment.ProcessPath, own.ImagePath, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            Release(search);
        }
    }


    /// <summary>
    /// The quick check asks the real question: a program that opened the file sharing
    /// everything still holds it.
    /// </summary>
    [Fact]
    public async Task AFileOpenedWithEverySharingAllowedIsStillHeldAsync()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string path = folder.WriteText("shared.txt", "shared");
        using FileStream held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        HolderSearch search = await new WindowsHolderFinder().FindAsync(path, false, TestContext.Current.CancellationToken);

        try
        {
            Assert.Contains(search.Holders, holder => holder.ProcessId == Environment.ProcessId);
        }
        finally
        {
            Release(search);
        }
    }

    [Fact]
    public async Task AHelperThatGoesSilentIsEndedAndTheSearchIsIncompleteAsync()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string helper = folder.WriteText("silent.cmd", "@echo {\"kind\":\"progress\"}\r\n@ping -n 30 127.0.0.1 >nul\r\n");
        Stopwatch elapsed = Stopwatch.StartNew();

        HolderSearch search = await StandIn(helper, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(1)).FindAsync(folder.Root, true, TestContext.Current.CancellationToken);

        Assert.Equal(HolderSearchStatus.Incomplete, search.Status);
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(5), $"The search took {elapsed.Elapsed.TotalSeconds:0.0} s.");
    }

    [Fact]
    public async Task AHelperThatKeepsGoingIsEndedAtTheTimeLimitWithWhatItFoundAsync()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        long startTime = Process.GetCurrentProcess().StartTime.ToFileTimeUtc();
        string holderLine = $"{{\"kind\":\"holder\",\"pid\":{Environment.ProcessId},\"start\":{startTime},\"name\":\"Test\",\"service\":null,\"critical\":false}}";
        string helper = folder.WriteText("endless.cmd", $"@echo {holderLine}\r\n:again\r\n@echo {{\"kind\":\"progress\"}}\r\n@ping -n 2 127.0.0.1 >nul\r\n@goto again\r\n");
        Stopwatch elapsed = Stopwatch.StartNew();

        HolderSearch search = await StandIn(helper, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(2)).FindAsync(folder.Root, true, TestContext.Current.CancellationToken);

        try
        {
            Assert.Equal(HolderSearchStatus.Incomplete, search.Status);
            Assert.Contains(search.Holders, holder => holder.ProcessId == Environment.ProcessId);
            Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(6), $"The search took {elapsed.Elapsed.TotalSeconds:0.0} s.");
        }
        finally
        {
            Release(search);
        }
    }

    [Fact]
    public async Task AHelperThatQuitsWithoutFinishingIsAFailedSearchAsync()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string helper = folder.WriteText("quits.cmd", "@echo {\"kind\":\"progress\"}\r\n@exit /b 1\r\n");

        HolderSearch search = await StandIn(helper, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5)).FindAsync(folder.Root, true, TestContext.Current.CancellationToken);

        Assert.Equal(HolderSearchStatus.Failed, search.Status);
    }

    /// <summary>
    /// Why the 0.3.0 lookup could spin for ever: asking a folder handle for its path waits
    /// while a program waits on that handle for the folder to change, which may never happen.
    /// File watchers do this all the time. The old handle scan asked every handle in the
    /// system for its path, in the app, with no way to stop a question that never returned.
    /// </summary>
    [Fact]
    public void AskingAWatchedFolderForItsPathWaitsUntilTheWatchEnds()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        using SafeFileHandle watched = CreateFileW(folder.Root, ListDirectory, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, BackupSemantics, 0);
        Assert.False(watched.IsInvalid);
        Thread watch = new Thread(() =>
        {
            byte[] changes = new byte[4096];
            _ = ReadDirectoryChangesW(watched, changes, changes.Length, false, NotifyFileName, out _, 0, 0);
        }) { IsBackground = true };
        watch.Start();
        Thread.Sleep(300);

        using ManualResetEventSlim answered = new ManualResetEventSlim();
        Thread question = new Thread(() =>
        {
            char[] path = new char[1024];
            _ = GetFinalPathNameByHandleW(watched, path, path.Length, 0);
            answered.Set();
        }) { IsBackground = true };
        question.Start();

        Assert.False(answered.Wait(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken), "The path came back while the folder was being watched.");

        folder.WriteText("change.txt", "ends the watch");

        Assert.True(answered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }
    #endregion

    #region Static Methods
    private static WindowsHolderFinder StandIn(string script, TimeSpan totalLimit, TimeSpan silenceLimit)
    {
        string commandProcessor = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
        return new WindowsHolderFinder(commandProcessor, ["/d", "/c", script], totalLimit, silenceLimit);
    }

    private static void Release(HolderSearch search)
    {
        foreach (IHeldProcess holder in search.Holders)
            holder.Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string fileName, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadDirectoryChangesW(SafeFileHandle directory, byte[] buffer, int length, [MarshalAs(UnmanagedType.Bool)] bool watchSubtree, uint filter, out int returned, nint overlapped, nint completion);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetFinalPathNameByHandleW(SafeFileHandle file, char[] path, int length, uint flags);
    #endregion
}
