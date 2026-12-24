using Bastion.Core.Enums;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Resolving and deleting the chosen path. Deleting uses the cleaner's deleter and all its
/// rules: each entry is opened by handle without following links, checked again at that
/// moment, and protected and excluded folders are refused.
/// </summary>
public interface IUnlockFileSystem
{
    /// <summary>
    /// The final path with every link followed; null when the path does not exist.
    /// </summary>
    public string? ResolveFinalPath(string path);

    public bool IsFolder(string path);

    /// <summary>
    /// Deletes the path; returns null when it is gone, or why something was left.
    /// </summary>
    public string? Delete(string path);

    /// <summary>
    /// Moves the path to the signed-in user's Recycle Bin with that user's own rights, never
    /// with administrator rights. When it can't go to the Recycle Bin nothing is deleted.
    /// </summary>
    public Task<RecycleResult> MoveToRecycleBinAsync(string path, CancellationToken cancellationToken);
}
