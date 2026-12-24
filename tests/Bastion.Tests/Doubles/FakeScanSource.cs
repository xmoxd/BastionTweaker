using System.Text;
using Bastion.Vault.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A scan source over files held in memory, remembering which ones were read.
/// </summary>
public sealed class FakeScanSource : IScanFileSource
{
    #region Fields
    private readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Properties
    public List<string> Read { get; } = [];

    public bool FailOpen { get; set; }

    public string? DeleteProblem { get; set; }
    #endregion

    #region Public Methods
    public void Add(string path, string contents)
    {
        files[path] = contents;
    }

    public IEnumerable<(string Path, long Length)> Files(string root, CancellationToken cancellationToken)
    {
        return files.Where(file => file.Key.StartsWith(root, StringComparison.OrdinalIgnoreCase)).Select(file => (file.Key, (long)file.Value.Length));
    }

    public string? ReadText(string path, string root, int maximumBytes)
    {
        Read.Add(path);
        return files.TryGetValue(path, out string? contents) ? contents : null;
    }

    public Stream OpenFile(string path, string root)
    {
        if (FailOpen)
            throw new IOException("The file is in use.");

        return new MemoryStream(Encoding.UTF8.GetBytes(files[path]), false);
    }

    public string? Delete(string path, string root)
    {
        if (DeleteProblem != null)
            return DeleteProblem;

        files.Remove(path);
        return null;
    }

    public bool Has(string path)
    {
        return files.ContainsKey(path);
    }
    #endregion
}
