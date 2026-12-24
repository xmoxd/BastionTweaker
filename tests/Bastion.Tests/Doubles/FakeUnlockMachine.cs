using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// The file system and holders Unlock sees: chosen paths and where they really lead, which
/// are folders, what holds them and what was deleted.
/// </summary>
public sealed class FakeUnlockMachine : IHolderFinder, IUnlockFileSystem, IInstallLocation
{
    #region Properties
    public Dictionary<string, string> FinalPaths { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Folders { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public List<IHeldProcess> Holders { get; } = [];

    public List<string> Deleted { get; } = [];

    public List<string> Recycled { get; } = [];

    /// <summary>
    /// How the next Recycle Bin move goes.
    /// </summary>
    public RecycleResult RecycleResult { get; set; } = RecycleResult.Moved;

    /// <summary>
    /// How far the holder search gets.
    /// </summary>
    public HolderSearchStatus SearchStatus { get; set; } = HolderSearchStatus.Complete;

    /// <summary>
    /// When set, the holder search waits for it and never finishes on its own.
    /// </summary>
    public TaskCompletionSource<HolderSearch>? PendingSearch { get; set; }

    /// <summary>
    /// When set, the holder search throws it.
    /// </summary>
    public Exception? SearchFailure { get; set; }

    public int FindCount { get; private set; }

    public bool Installed { get; set; }

    /// <summary>
    /// Whether this process runs from the installed folder; follows <see cref="Installed"/>
    /// unless set.
    /// </summary>
    public bool? RunningInstalled { get; set; }

    public string? AgentProblem { get; set; }

    public string InstalledFolder
    {
        get
        {
            return @"C:\Program Files\Bastion Tweaker";
        }
    }
    #endregion

    #region Public Methods
    public Task<HolderSearch> FindAsync(string finalPath, bool isFolder, CancellationToken cancellationToken)
    {
        FindCount++;

        if (SearchFailure != null)
            throw SearchFailure;

        if (PendingSearch != null)
            return PendingSearch.Task;

        return Task.FromResult(new HolderSearch(Holders.ToList(), SearchStatus));
    }

    public string? ResolveFinalPath(string path)
    {
        return FinalPaths.TryGetValue(path, out string? finalPath) ? finalPath : null;
    }

    public bool IsFolder(string path)
    {
        return Folders.Contains(path);
    }

    public string? Delete(string path)
    {
        Deleted.Add(path);
        FinalPaths.Remove(path);
        return null;
    }

    public Task<RecycleResult> MoveToRecycleBinAsync(string path, CancellationToken cancellationToken)
    {
        if (RecycleResult == RecycleResult.Moved)
        {
            Recycled.Add(path);
            FinalPaths.Remove(path);
        }

        return Task.FromResult(RecycleResult);
    }

    public bool IsInstalled()
    {
        return Installed;
    }

    public bool IsRunningInstalled()
    {
        return RunningInstalled ?? Installed;
    }

    public string? FindAgentProblem()
    {
        return AgentProblem;
    }
    #endregion
}
