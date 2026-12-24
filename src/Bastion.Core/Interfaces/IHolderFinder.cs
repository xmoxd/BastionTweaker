using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Finds what holds a file or anything inside a folder: Windows' Restart Manager first, then
/// the open handles of every process for anything it misses. The search has a time limit:
/// when it runs out, or gets stuck, the holders found so far come back marked incomplete.
/// </summary>
public interface IHolderFinder
{
    public Task<HolderSearch> FindAsync(string finalPath, bool isFolder, CancellationToken cancellationToken);
}
