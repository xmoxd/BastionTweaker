using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Storage;

namespace Bastion.Tests.Storage;

/// <summary>
/// The disk map walk over real folders in a temporary fixture: sizes in both forms,
/// kept levels, junctions left alone, unreadable folders recorded, progress and
/// cancellation.
/// </summary>
public sealed class DiskMapWorkflowTests : IDisposable
{
    #region Constants
    private const int LargeFileSize = 5_000;
    private const int SmallFileSize = 100;
    private const int JunctionTargetFileSize = 1024 * 1024;
    private const int AccessDeniedError = 5;
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly DiskMap diskMap = new DiskMap();
    #endregion

    #region Public Methods
    [Fact]
    public async Task MappingAFolderReportsLogicalAndAllocatedSizesForEachKeptLevelAsync()
    {
        folder.CreateFile(@"data\top.bin", LargeFileSize);
        folder.CreateFile(@"data\a\one.bin", LargeFileSize);
        folder.CreateFile(@"data\a\deep\two.bin", SmallFileSize);
        folder.CreateFile(@"data\b\three.bin", LargeFileSize);

        DiskMapResult result = await diskMap.MapAsync(folder.PathOf("data"), new DiskMapOptions { MaxDepth = 1 }, null, TestContext.Current.CancellationToken);

        DiskMapNode root = result.Root;
        Assert.Equal((3 * LargeFileSize) + SmallFileSize, root.LogicalSize);
        Assert.True(root.AllocatedSize >= 3 * LargeFileSize, $"Allocated size {root.AllocatedSize} is smaller than the large files.");
        Assert.NotEqual(root.LogicalSize, root.AllocatedSize);
        Assert.Equal(4, root.FileCount);
        Assert.Equal(3, root.FolderCount);
        Assert.NotNull(root.LastWriteTime);

        Assert.Equal(2, root.Children.Count);
        DiskMapNode a = Assert.Single(root.Children, node => node.Path.EndsWith(@"\a", StringComparison.Ordinal));
        Assert.Equal(LargeFileSize + SmallFileSize, a.LogicalSize);
        Assert.Equal(1, a.Depth);
        Assert.Empty(a.Children);
        Assert.Equal(root.AllocatedSize, root.Children.Sum(child => child.AllocatedSize) + diskMap.GetFile(folder.PathOf(@"data\top.bin"))!.AllocatedSize);
        Assert.Empty(result.UnreadableFolders);
        Assert.Empty(result.SkippedLinks);
    }

    [Fact]
    public async Task AJunctionIsRecordedButNeverFollowedAsync()
    {
        string target = folder.CreateFolder("target");
        folder.CreateFile(@"target\big.bin", JunctionTargetFileSize);
        folder.CreateFile(@"scanned\own.bin", LargeFileSize);
        string junction = folder.CreateJunction(@"scanned\link", target);

        DiskMapResult result = await diskMap.MapAsync(folder.PathOf("scanned"), new DiskMapOptions { MaxDepth = 1 }, null, TestContext.Current.CancellationToken);

        Assert.Equal(LargeFileSize, result.Root.LogicalSize);
        Assert.Equal(1, result.Root.FileCount);
        Assert.Equal(0, result.Root.FolderCount);
        Assert.Empty(result.Root.Children);
        SkippedLink link = Assert.Single(result.SkippedLinks);
        Assert.Equal(junction, link.Path);
        Assert.Equal(SkippedLinkKind.Junction, link.Kind);

        DiskMapResult linkResult = await diskMap.MapAsync(junction, new DiskMapOptions(), null, TestContext.Current.CancellationToken);

        Assert.Equal(0, linkResult.Root.LogicalSize);
        Assert.Equal(junction, Assert.Single(linkResult.SkippedLinks).Path);
    }

    [Fact]
    public async Task AFolderThatCannotBeReadIsRecordedAndTheRestIsStillCountedAsync()
    {
        folder.CreateFile(@"mixed\readable\file.bin", LargeFileSize);
        folder.CreateFile(@"mixed\locked\secret.bin", LargeFileSize);
        string locked = folder.DenyListing(@"mixed\locked");

        DiskMapResult result = await diskMap.MapAsync(folder.PathOf("mixed"), new DiskMapOptions(), null, TestContext.Current.CancellationToken);

        UnreadableFolder unreadable = Assert.Single(result.UnreadableFolders);
        Assert.Equal(locked, unreadable.Path);
        Assert.Equal(AccessDeniedError, unreadable.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(unreadable.Reason));
        Assert.Equal(LargeFileSize, result.Root.LogicalSize);
    }

    [Fact]
    public async Task ExcludedFoldersAreSkippedAndMatchingFilesAreCollectedAsync()
    {
        folder.CreateFile(@"tree\keep\Project.csproj", SmallFileSize);
        folder.CreateFile(@"tree\skip\Hidden.csproj", SmallFileSize);
        folder.CreateFile(@"tree\keep\notes.txt", LargeFileSize);
        DiskMapOptions options = new DiskMapOptions { ExcludedFolderNames = ["SKIP"], FileFilter = name => name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) };

        DiskMapResult result = await diskMap.MapAsync(folder.PathOf("tree"), options, null, TestContext.Current.CancellationToken);

        DiskMapFile match = Assert.Single(result.MatchedFiles);
        Assert.Equal(folder.PathOf(@"tree\keep\Project.csproj"), match.Path);
        Assert.Equal(SmallFileSize, match.LogicalSize);
        Assert.Equal(SmallFileSize + LargeFileSize, result.Root.LogicalSize);
    }

    [Fact]
    public async Task ProgressIsReportedAndEndsWithTheFinalTotalsAsync()
    {
        for (int index = 0; index < 20; index++)
        {
            folder.CreateFile($@"many\folder{index}\file.bin", SmallFileSize);
        }

        CollectingProgress<DiskMapProgress> progress = new CollectingProgress<DiskMapProgress>();
        DiskMapOptions options = new DiskMapOptions { ProgressInterval = TimeSpan.FromMilliseconds(1) };

        DiskMapResult result = await diskMap.MapAsync(folder.PathOf("many"), options, progress, TestContext.Current.CancellationToken);

        DiskMapProgress last = progress.Reports[^1];
        Assert.Equal(result.Root.FolderCount + 1, last.FoldersScanned);
        Assert.Equal(result.Root.FileCount, last.FilesScanned);
        Assert.Equal(result.Root.LogicalSize, last.LogicalSize);
        Assert.Equal(result.Root.AllocatedSize, last.AllocatedSize);
    }

    [Fact]
    public async Task CancellingTheWalkStopsItWithAnOperationCanceledExceptionAsync()
    {
        folder.CreateFile(@"cancel\file.bin", SmallFileSize);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => diskMap.MapAsync(folder.PathOf("cancel"), new DiskMapOptions(), null, cancellation.Token));
    }

    [Fact]
    public async Task MappingAMissingFolderThrowsAsync()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => diskMap.MapAsync(folder.PathOf("missing"), new DiskMapOptions(), null, TestContext.Current.CancellationToken));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
