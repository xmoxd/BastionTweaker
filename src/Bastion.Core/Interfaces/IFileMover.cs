using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Moves a file or folder to another drive with the signed-in person's own rights: copy,
/// verify by size and hash, then remove the original. A move is all or nothing until the
/// originals are removed; any failure or cancellation removes the partial copy and leaves
/// the original untouched.
/// </summary>
public interface IFileMover
{
    public Task<MoveResult> MoveAsync(MoveRequest request, IProgress<MoveProgress>? progress, CancellationToken cancellationToken);
}
