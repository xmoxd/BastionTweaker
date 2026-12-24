using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.App.SampleData;

/// <summary>
/// Large files on the fictional PC: the rows the Figma frame shows plus a few smaller ones,
/// and a mover that only pretends. It reports progress for a few seconds, honours Cancel and
/// touches no file.
/// </summary>
public sealed class SampleLargeFiles : ILargeFileScanner, IFileMover, ILargeFileBoundariesSource
{
    #region Constants
    private const long Megabyte = 1024L * 1024;
    private const long Gigabyte = 1024L * Megabyte;
    private const int CopySteps = 40;
    private static readonly TimeSpan StepDelay = TimeSpan.FromMilliseconds(100);
    #endregion

    #region Static Fields
    private static readonly InstalledGame racing = new InstalledGame { Name = "Adventure Works Racing", InstallPath = @"D:\SteamLibrary\steamapps\common\Adventure Works Racing", Source = "Steam" };
    #endregion

    #region Fields
    private readonly Lock gate = new Lock();
    private readonly HashSet<string> moved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider timeProvider;
    #endregion

    public SampleLargeFiles(TimeProvider timeProvider)
    {
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public LargeFileBoundaries GetBoundaries()
    {
        return new LargeFileBoundaries([@"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData"], [racing]);
    }

    public async Task<LargeFileReport> ScanAsync(LargeFileRequest request, IProgress<DiskMapProgress>? progress, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetLocalNow();
        for (int index = 1; index <= 10; index++)
        {
            await Task.Delay(StepDelay, cancellationToken).ConfigureAwait(false);
            progress?.Report(new DiskMapProgress { FoldersScanned = index * 4_210L, FilesScanned = index * 31_877L });
        }

        List<LargeFileItem> items;
        lock (gate)
        {
            items = CreateItems(now)
                .Where(item => !moved.Contains(item.Path))
                .Where(item => item.SizeOnDisk >= request.MinimumSize)
                .Where(item => request.DriveRoots.Any(root => item.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(item => item.SizeOnDisk)
                .ToList();
        }

        return new LargeFileReport { Items = items, DriveRoots = request.DriveRoots, MinimumSize = request.MinimumSize, ScannedAt = now };
    }

    public async Task<MoveResult> MoveAsync(MoveRequest request, IProgress<MoveProgress>? progress, CancellationToken cancellationToken)
    {
        DateTimeOffset startedAt = timeProvider.GetUtcNow();
        LargeFileItem? item = CreateItems(timeProvider.GetLocalNow()).FirstOrDefault(candidate => string.Equals(candidate.Path, request.SourcePath, StringComparison.OrdinalIgnoreCase));
        long total = item?.LogicalSize ?? Gigabyte;
        long files = item == null ? 1 : Math.Max(1, item.FileCount);
        string destination = Path.Combine(request.DestinationFolder, Path.GetFileName(request.SourcePath));
        try
        {
            for (int index = 1; index <= CopySteps; index++)
            {
                await Task.Delay(StepDelay, cancellationToken).ConfigureAwait(false);
                progress?.Report(new MoveProgress { Step = 1, BytesDone = total * index / CopySteps, BytesTotal = total });
            }

            for (int index = 1; index <= CopySteps / 2; index++)
            {
                await Task.Delay(StepDelay, cancellationToken).ConfigureAwait(false);
                progress?.Report(new MoveProgress { Step = 2, BytesDone = total * index * 2 / CopySteps, BytesTotal = total });
            }
        }
        catch (OperationCanceledException)
        {
            return new MoveResult { Outcome = MoveOutcome.Cancelled, SourcePath = request.SourcePath, DestinationPath = destination, StartedAt = startedAt, FinishedAt = timeProvider.GetUtcNow() };
        }

        progress?.Report(new MoveProgress { Step = 3, BytesDone = total, BytesTotal = total });
        await Task.Delay(StepDelay, CancellationToken.None).ConfigureAwait(false);
        lock (gate)
        {
            moved.Add(request.SourcePath);
        }

        return new MoveResult { Outcome = MoveOutcome.Moved, SourcePath = request.SourcePath, DestinationPath = destination, BytesMoved = total, FileCount = files, StartedAt = startedAt, FinishedAt = timeProvider.GetUtcNow() };
    }
    #endregion

    #region Static Methods
    private static List<LargeFileItem> CreateItems(DateTimeOffset now)
    {
        return
        [
            Folder(racing.InstallPath, 64.0, 2_814, now.AddDays(-2), racing),
            Folder(@"C:\Users\alex\Videos\Recordings", 48.3, 312, now.AddDays(-276), null),
            File(@"C:\Users\alex\Documents\backup-2025.zip", 22.7, now.AddDays(-380)),
            Folder(@"C:\Users\alex\AppData\Local\Fabrikam Studio\Cache", 11.4, 18_402, now.AddDays(-214), null),
            File(@"C:\Users\alex\Downloads\Win11_English_x64.iso", 6.2, now.AddDays(-428)),
            File(@"C:\Users\alex\Videos\Holiday 2025.mp4", 4.1, now.AddDays(-336)),
            File(@"D:\Archive\Woodgrove site photos.7z", 0.84, now.AddDays(-610)),
            File(@"C:\Users\alex\Downloads\Contoso Studio Setup.exe", 0.62, now.AddDays(-95)),
            Folder(@"D:\Projects\Woodgrove\assets\renders", 0.55, 1_204, now.AddDays(-41), null),
            File(@"C:\Users\alex\Music\Live set.flac", 0.31, now.AddDays(-160)),
            File(@"D:\Projects\Tailspin\data\telemetry.sqlite", 0.18, now.AddDays(-6))
        ];
    }

    private static LargeFileItem Folder(string path, double gigabytes, long fileCount, DateTimeOffset lastChanged, InstalledGame? game)
    {
        long size = (long)(gigabytes * Gigabyte);
        return new LargeFileItem { Path = path, IsFolder = true, SizeOnDisk = size, LogicalSize = size - (fileCount * 2_048), FileCount = fileCount, LastChanged = lastChanged, GameName = game?.Name, GameSource = game?.Source };
    }

    private static LargeFileItem File(string path, double gigabytes, DateTimeOffset lastChanged)
    {
        long size = (long)(gigabytes * Gigabyte);
        return new LargeFileItem { Path = path, SizeOnDisk = size, LogicalSize = size, FileCount = 1, LastChanged = lastChanged };
    }
    #endregion
}
