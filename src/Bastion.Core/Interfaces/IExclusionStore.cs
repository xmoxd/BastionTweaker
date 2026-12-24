namespace Bastion.Core.Interfaces;

/// <summary>
/// The exclusion list kept in Bastion's data folder, managed with "exclude add",
/// "exclude remove" and "exclude list".
/// </summary>
public interface IExclusionStore
{
    /// <summary>
    /// Returns the excluded paths, as full paths, in the order they were added.
    /// </summary>
    public IReadOnlyList<string> Load();

    /// <summary>
    /// Adds the path as a full path. Returns false when it was already in the list.
    /// </summary>
    public bool Add(string path);

    /// <summary>
    /// Removes the path. Returns false when it was not in the list.
    /// </summary>
    public bool Remove(string path);
}
