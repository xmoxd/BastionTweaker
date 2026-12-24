using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Asks git about folders. Bastion never reads a repository's index itself.
/// </summary>
public interface IGitRepository
{
    /// <summary>
    /// Says, for each folder and in the same order, whether git tracks any file inside it.
    /// Git is run once for each repository the folders are in, not once for each folder,
    /// and not at all for folders outside every repository.
    /// </summary>
    public Task<IReadOnlyList<GitTrackingResult>> GetTrackingAsync(IReadOnlyList<string> folders, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the top folder of the working tree that contains the folder, or null when
    /// git cannot say: the folder is in no repository, git is not installed or was not run.
    /// </summary>
    public Task<string?> FindRepositoryRootAsync(string folder, CancellationToken cancellationToken);
}
