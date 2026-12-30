using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Cleaning;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// A temporary file another program has open is handed to Windows to delete at the next
/// restart and reported as such, but only for a target that allows it and only when the
/// file passes every rule a deletion would. Windows is never really asked: a recording
/// double stands in for it.
/// </summary>
public sealed class RemoveAtRestartTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    #endregion

    #region Public Methods
    [Fact]
    public void AFileInUseIsRemovedAtRestartWhenTheTargetAllowsIt()
    {
        string file = folder.CreateFile(@"Temp\contoso-setup.log", 2_000);
        RecordingRestartDeleter restart = new RecordingRestartDeleter();
        List<CleanSkip> skipped = [];

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            HandleDeleter deleter = new HandleDeleter([], new ExclusionList([]), restart);
            deleter.Delete(new DeleteTarget { Path = file, ResolvedRoot = FinalPath.Resolve(folder.PathOf("Temp")), RemoveAtRestartWhenInUse = true }, CleanItemKind.TemporaryEntry, skipped);
        }

        CleanSkip skip = Assert.Single(skipped);
        Assert.Equal(CleanSkipReason.RemovedAtRestart, skip.Reason);
        Assert.Equal(FinalPath.Resolve(file), Assert.Single(restart.Paths), ignoreCase: true);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void AFileInUseIsSkippedWhenTheTargetOrWindowsDoesNotAllowIt()
    {
        string file = folder.CreateFile(@"Temp\fabrikam.tmp", 2_000);
        string excluded = folder.CreateFile(@"Temp\northwind.tmp", 2_000);
        RecordingRestartDeleter restart = new RecordingRestartDeleter();
        RecordingRestartDeleter refusing = new RecordingRestartDeleter { Accepts = false };
        string root = FinalPath.Resolve(folder.PathOf("Temp"));
        List<CleanSkip> skipped = [];

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (new FileStream(excluded, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            new HandleDeleter([], new ExclusionList([]), restart).Delete(new DeleteTarget { Path = file, ResolvedRoot = root }, CleanItemKind.CacheEntry, skipped);
            new HandleDeleter([], new ExclusionList([]), refusing).Delete(new DeleteTarget { Path = file, ResolvedRoot = root, RemoveAtRestartWhenInUse = true }, CleanItemKind.TemporaryEntry, skipped);
            new HandleDeleter([], new ExclusionList([excluded]), restart).Delete(new DeleteTarget { Path = excluded, ResolvedRoot = root, RemoveAtRestartWhenInUse = true }, CleanItemKind.TemporaryEntry, skipped);
        }

        Assert.Equal([CleanSkipReason.InUse, CleanSkipReason.InUse, CleanSkipReason.Excluded], skipped.Select(skip => skip.Reason));
        Assert.Empty(restart.Paths);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
