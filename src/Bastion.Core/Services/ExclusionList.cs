namespace Bastion.Core.Services;

/// <summary>
/// Paths left out of scanning and cleaning. Each is kept as a full path without a
/// trailing separator, and paths are matched on whole segments without regard to letter
/// case, so excluding ...\artifacts covers ...\artifacts\bin but never ...\artifacts2.
/// </summary>
public sealed class ExclusionList
{
    #region Properties
    /// <summary>
    /// The excluded paths, normalized, without empty entries or duplicates.
    /// </summary>
    public IReadOnlyList<string> Paths { get; }
    #endregion

    public ExclusionList(IEnumerable<string?> paths)
    {
        Paths = StoragePath.DistinctPaths(paths);
    }

    #region Public Methods
    /// <summary>
    /// Returns the excluded path that the path is, or lies inside, or null.
    /// </summary>
    public string? FindExcluding(string path)
    {
        return Paths.FirstOrDefault(excluded => StoragePath.IsSameOrInside(path, excluded));
    }

    /// <summary>
    /// True when the path is an excluded path or lies inside one.
    /// </summary>
    public bool IsExcluded(string path)
    {
        return FindExcluding(path) != null;
    }

    /// <summary>
    /// True when the path is excluded or holds an excluded path somewhere inside it, so
    /// deleting it whole would reach something excluded.
    /// </summary>
    public bool Overlaps(string path)
    {
        return Paths.Any(excluded => StoragePath.Overlaps(path, excluded));
    }
    #endregion
}
