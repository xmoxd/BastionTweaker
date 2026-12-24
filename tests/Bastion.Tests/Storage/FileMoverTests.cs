using System.Diagnostics;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Storage.Moving;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Storage;

/// <summary>
/// Moving a file or folder: copy, verify by size and hash, then remove the originals
/// through the handles held since before the copy. Anything that cannot be moved
/// faithfully is refused before a byte is copied, and a cancelled move leaves the source
/// untouched and no partial copy behind.
///
/// The tests move within one drive through the test-only constructor, since a build
/// machine may have only one; the rule that Bastion itself requires another drive is
/// tested on its own.
/// </summary>
public sealed class FileMoverTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedLargeFileBoundaries boundaries = new FixedLargeFileBoundaries();
    #endregion

    #region Public Methods
    [Fact]
    public async Task AFolderIsCopiedVerifiedAndItsOriginalsRemovedAsync()
    {
        folder.CreateFile(@"source\Recordings\a.mp4", 300_000);
        folder.CreateFile(@"source\Recordings\nested\b.mp4", 200_000);
        folder.CreateFolder(@"source\Recordings\empty");
        File.SetLastWriteTimeUtc(folder.PathOf(@"source\Recordings\a.mp4"), new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc));
        byte[] original = File.ReadAllBytes(folder.PathOf(@"source\Recordings\nested\b.mp4"));
        string destination = folder.CreateFolder("other drive");
        RecordingProgress progress = new RecordingProgress();

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Recordings", destination), progress, TestContext.Current.CancellationToken);

        Assert.Equal(MoveOutcome.Moved, result.Outcome);
        Assert.Equal((500_000L, 2L), (result.BytesMoved, result.FileCount));
        Assert.False(Directory.Exists(folder.PathOf(@"source\Recordings")));
        Assert.Equal(original, File.ReadAllBytes(Path.Join(destination, @"Recordings\nested\b.mp4")));
        Assert.True(Directory.Exists(Path.Join(destination, @"Recordings\empty")));
        Assert.Equal(new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Join(destination, @"Recordings\a.mp4")));
        Assert.Equal([1, 2, 3], progress.Steps.Distinct());
    }

    [Fact]
    public async Task ASingleFileIsMovedWithItsAlternateDataStreamAsync()
    {
        string file = folder.CreateFile(@"source\setup.iso", 100_000);
        File.WriteAllText(file + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        string destination = folder.CreateFolder("other drive");

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\setup.iso", destination), null, TestContext.Current.CancellationToken);

        Assert.True(result.Outcome == MoveOutcome.Moved, $"{result.Outcome} {result.Detail} {result.ProblemPath}");
        Assert.False(File.Exists(file));
        Assert.Equal("[ZoneTransfer]\r\nZoneId=3\r\n", File.ReadAllText(Path.Join(destination, "setup.iso") + ":Zone.Identifier"));
    }

    [Fact]
    public async Task AFolderHoldingALinkIsRefusedAndTheLinkIsNeverFollowedAsync()
    {
        string target = folder.CreateFile(@"elsewhere\secret.txt", 1_000);
        folder.CreateFile(@"source\Cache\data.bin", 5_000);
        folder.CreateJunction(@"source\Cache\link", folder.PathOf("elsewhere"));
        string destination = folder.CreateFolder("other drive");

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Cache", destination), null, TestContext.Current.CancellationToken);

        Assert.Equal((MoveOutcome.Refused, MoveRefusal.HoldsLink), (result.Outcome, result.Refusal));
        Assert.EndsWith(@"Cache\link", result.ProblemPath, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(target));
        Assert.True(File.Exists(folder.PathOf(@"source\Cache\data.bin")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
    }

    [Fact]
    public async Task ALinkAsTheSourceIsRefusedAsync()
    {
        folder.CreateFile(@"elsewhere\secret.txt", 1_000);
        folder.CreateJunction(@"source\link", folder.PathOf("elsewhere"));

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\link", folder.CreateFolder("other drive")), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.SourceIsLink, result.Refusal);
        Assert.True(File.Exists(folder.PathOf(@"elsewhere\secret.txt")));
    }

    [Fact]
    public async Task ACancelledMoveRemovesThePartialCopyAndLeavesTheSourceAsync()
    {
        folder.CreateFile(@"source\Big\one.bin", 20_000_000);
        folder.CreateFile(@"source\Big\two.bin", 20_000_000);
        string destination = folder.CreateFolder("other drive");
        using CancellationTokenSource cancel = new CancellationTokenSource();
        CancellingProgress progress = new CancellingProgress(cancel, 1);

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Big", destination), progress, cancel.Token);

        Assert.Equal(MoveOutcome.Cancelled, result.Outcome);
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
        Assert.Equal(20_000_000, new FileInfo(folder.PathOf(@"source\Big\one.bin")).Length);
        Assert.Equal(20_000_000, new FileInfo(folder.PathOf(@"source\Big\two.bin")).Length);
    }

    [Fact]
    public async Task ACancelWhileCheckingTheCopyAlsoRollsBackAsync()
    {
        folder.CreateFile(@"source\Big\one.bin", 20_000_000);
        string destination = folder.CreateFolder("other drive");
        using CancellationTokenSource cancel = new CancellationTokenSource();

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Big", destination), new CancellingProgress(cancel, 2), cancel.Token);

        Assert.Equal(MoveOutcome.Cancelled, result.Outcome);
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
        Assert.True(File.Exists(folder.PathOf(@"source\Big\one.bin")));
    }

    [Fact]
    public async Task AnExistingDestinationIsRefusedAndKeptAsync()
    {
        folder.CreateFile(@"source\Videos\a.mp4", 1_000);
        string destination = folder.CreateFolder("other drive");
        string existing = folder.CreateFile(@"other drive\Videos\keep.txt", 10);

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Videos", destination), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.DestinationExists, result.Refusal);
        Assert.True(File.Exists(existing));
        Assert.True(File.Exists(folder.PathOf(@"source\Videos\a.mp4")));
    }

    [Fact]
    public async Task ADestinationInsideTheSourceIsRefusedAsync()
    {
        folder.CreateFile(@"source\Videos\a.mp4", 1_000);
        string inside = folder.CreateFolder(@"source\Videos\backup");

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Videos", inside), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.DestinationInsideSource, result.Refusal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(inside));
    }

    [Fact]
    public async Task AFileWithMoreThanOneHardLinkIsRefusedAsync()
    {
        string file = folder.CreateFile(@"source\Shared\data.bin", 1_000);
        Run("cmd.exe", "/c", "mklink", "/H", folder.PathOf(@"elsewhere-link.bin"), file);

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Shared", folder.CreateFolder("other drive")), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.HardLinks, result.Refusal);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task AFileOnlyInTheCloudIsRefusedAsync()
    {
        string file = folder.CreateFile(@"source\OneDrive\report.docx", 1_000);
        File.SetAttributes(file, FileAttributes.Offline);

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\OneDrive", folder.CreateFolder("other drive")), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.CloudOnly, result.Refusal);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task AFileEncryptedForTheUserIsRefusedAsync()
    {
        string file = folder.CreateFile(@"source\Private\notes.txt", 1_000);

        try
        {
            File.Encrypt(file);
        }
        catch (Exception exception) when (exception is IOException || exception is PlatformNotSupportedException || exception is UnauthorizedAccessException)
        {
            Assert.Skip($"Windows' file encryption is not available here: {exception.Message}");
        }

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Private", folder.CreateFolder("other drive")), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.Encrypted, result.Refusal);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task AFileAnotherProgramIsWritingIsRefusedAsync()
    {
        string file = folder.CreateFile(@"source\Logs\live.log", 1_000);
        using FileStream writer = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Logs", folder.CreateFolder("other drive")), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.InUse, result.Refusal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder.PathOf("other drive")));
    }

    [Fact]
    public async Task NothingCanWriteToASourceFileWhileItIsBeingMovedAsync()
    {
        string file = folder.CreateFile(@"source\Big\one.bin", 20_000_000);
        string destination = folder.CreateFolder("other drive");
        bool? writeRefused = null;
        ActionProgress progress = new ActionProgress(report =>
        {
            if (report.Step != 2 || writeRefused != null)
                return;

            try
            {
                using FileStream writer = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                writeRefused = false;
            }
            catch (IOException)
            {
                writeRefused = true;
            }
        });

        MoveResult result = await CreateMover().MoveAsync(Request(@"source\Big", destination), progress, TestContext.Current.CancellationToken);

        Assert.Equal(MoveOutcome.Moved, result.Outcome);
        Assert.True(writeRefused);
    }

    [Fact]
    public async Task AGameFolderIsNeverMovedAsync()
    {
        folder.CreateFile(@"Games\Racing\game.exe", 1_000);
        boundaries.Games.Add(new InstalledGame { Name = "Adventure Works Racing", InstallPath = folder.PathOf(@"Games\Racing"), Source = "Steam" });

        MoveResult inside = await CreateMover().MoveAsync(Request(@"Games\Racing", folder.CreateFolder("other drive")), null, TestContext.Current.CancellationToken);
        MoveResult holding = await CreateMover().MoveAsync(Request("Games", folder.PathOf("other drive")), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.GameFolder, inside.Refusal);
        Assert.Equal(MoveRefusal.GameFolder, holding.Refusal);
        Assert.True(File.Exists(folder.PathOf(@"Games\Racing\game.exe")));
    }

    [Fact]
    public async Task ASystemOrProgramFolderIsNeverMovedAsync()
    {
        folder.CreateFile(@"Program Files\Tool\tool.exe", 1_000);
        boundaries.Forbidden.Add(folder.PathOf(@"Program Files\Tool"));

        MoveResult result = await CreateMover().MoveAsync(Request("Program Files", folder.CreateFolder("other drive")), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.NotAllowed, result.Refusal);
    }

    [Fact]
    public async Task BastionsOwnMoverRequiresAnotherDriveAsync()
    {
        folder.CreateFile(@"source\Videos\a.mp4", 1_000);
        FileMover mover = new FileMover(new CurrentUserRights(), boundaries, new FixedTimeProvider(DateTimeOffset.UtcNow));

        MoveResult result = await mover.MoveAsync(Request(@"source\Videos", folder.CreateFolder("other drive")), null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.SameDrive, result.Refusal);
        Assert.True(File.Exists(folder.PathOf(@"source\Videos\a.mp4")));
    }
    #endregion

    #region Private Methods
    [Fact]
    public async Task MissingDestinationFoldersAreCreatedAndKeptAfterAMoveAsync()
    {
        folder.CreateFile(@"source\Videos\Recordings\a.mp4", 1_000);
        string drive = folder.CreateFolder("other drive");
        string destination = Path.Join(drive, @"Moved from C\Videos");
        MoveRequest request = Request(@"source\Videos\Recordings", destination);

        MoveResult result = await CreateMover().MoveAsync(new MoveRequest { SourcePath = request.SourcePath, DestinationFolder = destination, CreateDestinationFolder = true }, null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveOutcome.Moved, result.Outcome);
        Assert.True(File.Exists(Path.Join(destination, @"Recordings\a.mp4")));
    }

    [Fact]
    public async Task FoldersCreatedForAMoveThatDoesNotFinishAreRemovedAgainAsync()
    {
        folder.CreateFile(@"source\Big\one.bin", 20_000_000);
        string drive = folder.CreateFolder("other drive");
        string destination = Path.Join(drive, @"Moved from C\Data");
        using CancellationTokenSource cancel = new CancellationTokenSource();

        MoveResult result = await CreateMover().MoveAsync(new MoveRequest { SourcePath = folder.PathOf(@"source\Big"), DestinationFolder = destination, CreateDestinationFolder = true }, new CancellingProgress(cancel, 1), cancel.Token);

        Assert.Equal(MoveOutcome.Cancelled, result.Outcome);
        Assert.Empty(Directory.EnumerateFileSystemEntries(drive));
        Assert.True(File.Exists(folder.PathOf(@"source\Big\one.bin")));
    }

    [Fact]
    public async Task ALinkOnTheWayToTheDestinationIsRefusedAndNeverFollowedAsync()
    {
        folder.CreateFile(@"source\Videos\a.mp4", 1_000);
        string drive = folder.CreateFolder("other drive");
        string elsewhere = folder.CreateFolder("elsewhere");
        folder.CreateJunction(@"other drive\Moved from C", elsewhere);

        MoveResult result = await CreateMover().MoveAsync(new MoveRequest { SourcePath = folder.PathOf(@"source\Videos"), DestinationFolder = Path.Join(drive, @"Moved from C\Videos"), CreateDestinationFolder = true }, null, TestContext.Current.CancellationToken);

        Assert.Equal(MoveRefusal.DestinationUnavailable, result.Refusal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));
        Assert.True(File.Exists(folder.PathOf(@"source\Videos\a.mp4")));
    }

    private FileMover CreateMover()
    {
        return new FileMover(new CurrentUserRights(), boundaries, new FixedTimeProvider(DateTimeOffset.UtcNow), false);
    }

    private MoveRequest Request(string relativeSource, string destination)
    {
        return new MoveRequest { SourcePath = folder.PathOf(relativeSource), DestinationFolder = destination };
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static void Run(string fileName, params string[] arguments)
    {
        ProcessStartInfo start = new ProcessStartInfo(fileName) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };

        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);

        using Process process = Process.Start(start)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
    #endregion

    private sealed class FixedLargeFileBoundaries : ILargeFileBoundariesSource
    {
        public List<string> Forbidden { get; } = [];

        public List<InstalledGame> Games { get; } = [];

        public LargeFileBoundaries GetBoundaries()
        {
            return new LargeFileBoundaries(Forbidden, Games);
        }
    }

    private sealed class RecordingProgress : IProgress<MoveProgress>
    {
        public List<int> Steps { get; } = [];

        public void Report(MoveProgress value)
        {
            Steps.Add(value.Step);
        }
    }

    /// <summary>
    /// Cancels the move the moment it reports the given step, from the mover's own thread.
    /// </summary>
    private sealed class CancellingProgress : IProgress<MoveProgress>
    {
        private readonly CancellationTokenSource cancel;
        private readonly int step;

        public CancellingProgress(CancellationTokenSource cancel, int step)
        {
            this.cancel = cancel;
            this.step = step;
        }

        public void Report(MoveProgress value)
        {
            if (value.Step == step)
                cancel.Cancel();
        }
    }

    private sealed class ActionProgress : IProgress<MoveProgress>
    {
        private readonly Action<MoveProgress> action;

        public ActionProgress(Action<MoveProgress> action)
        {
            this.action = action;
        }

        public void Report(MoveProgress value)
        {
            action(value);
        }
    }
}
