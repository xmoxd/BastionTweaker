using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Large files as a test sets them: the items a search finds, the boundaries, and how a
/// move ends. A move can be held open until it is cancelled, to test Cancel.
/// </summary>
public sealed class ScriptedLargeFiles : ILargeFileScanner, IFileMover, ILargeFileBoundariesSource
{
    #region Properties
    public List<LargeFileItem> Items { get; } = [];

    public List<string> ForbiddenPaths { get; } = [];

    public List<InstalledGame> Games { get; } = [];

    public List<LargeFileRequest> Searches { get; } = [];

    public List<MoveRequest> MoveRequests { get; } = [];

    public int UnreadableFolderCount { get; set; }

    public DateTimeOffset ScannedAt { get; set; }

    /// <summary>
    /// How a move ends. Null makes it wait until it is cancelled.
    /// </summary>
    public MoveOutcome? MoveOutcome { get; set; } = Bastion.Core.Enums.MoveOutcome.Moved;

    public MoveRefusal MoveRefusal { get; set; }

    public string? ProblemPath { get; set; }
    #endregion

    #region Public Methods
    public Task<LargeFileReport> ScanAsync(LargeFileRequest request, IProgress<DiskMapProgress>? progress, CancellationToken cancellationToken)
    {
        Searches.Add(request);
        List<LargeFileItem> found = Items.Where(item => item.SizeOnDisk >= request.MinimumSize).ToList();
        return Task.FromResult(new LargeFileReport { Items = found, DriveRoots = request.DriveRoots, MinimumSize = request.MinimumSize, ScannedAt = ScannedAt, UnreadableFolderCount = UnreadableFolderCount });
    }

    public async Task<MoveResult> MoveAsync(MoveRequest request, IProgress<MoveProgress>? progress, CancellationToken cancellationToken)
    {
        MoveRequests.Add(request);
        LargeFileItem? item = Items.FirstOrDefault(candidate => string.Equals(candidate.Path, request.SourcePath, StringComparison.OrdinalIgnoreCase));
        string destination = Path.Join(request.DestinationFolder, Path.GetFileName(request.SourcePath));
        MoveOutcome outcome;

        if (MoveOutcome == null)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }

            outcome = Bastion.Core.Enums.MoveOutcome.Cancelled;
        }
        else
        {
            outcome = MoveOutcome.Value;
        }

        return new MoveResult { Outcome = outcome, Refusal = MoveRefusal, SourcePath = request.SourcePath, DestinationPath = destination, ProblemPath = ProblemPath, BytesMoved = item?.LogicalSize ?? 0, FileCount = item?.FileCount ?? 1, FinishedAt = ScannedAt };
    }

    public LargeFileBoundaries GetBoundaries()
    {
        return new LargeFileBoundaries(ForbiddenPaths, Games);
    }
    #endregion
}
