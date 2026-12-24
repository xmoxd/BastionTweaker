using System.Text;
using Bastion.Vault.Interfaces;

namespace Bastion.App.SampleData;

/// <summary>
/// The exposed-secrets scan in sample data mode: a few fictional files in alex's Desktop,
/// Documents and Downloads, held in memory. Their key and token values are made up when
/// the app starts and are obviously fake; no folder on the PC is read.
/// </summary>
public sealed class SampleScanSource : IScanFileSource
{
    #region Constants
    private const string Desktop = @"C:\Users\alex\Desktop";
    private const string Documents = @"C:\Users\alex\Documents";
    private const string Downloads = @"C:\Users\alex\Downloads";
    #endregion

    #region Fields
    private readonly string[] roots = [Desktop, Documents, Downloads];
    private readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    #endregion

    public SampleScanSource()
    {
        string fakeBody = new string('A', 64);
        string fakeToken = "gh" + "p_" + string.Concat(Enumerable.Repeat("SampleOnly", 4))[..36];
        files[Path.Join(Desktop, "deploy-key.pem")] = "-----BEGIN " + "PRIVATE KEY-----\n" + fakeBody + "\n-----END " + "PRIVATE KEY-----\n";
        files[Path.Join(Desktop, "old-signing.pfx")] = "sample certificate bytes";
        files[Path.Join(Documents, "notes", "ci-setup.txt")] = string.Concat(Enumerable.Repeat("Notes about the build server.\n", 11)) + "deploy token: " + fakeToken + "\n";
        files[Path.Join(Downloads, "server.ppk")] = "PuTTY-User-Key-File-3: ssh-ed25519\nEncryption: none\nComment: sample\n";
        files[Path.Join(Downloads, "sample-app", ".env")] = "APP_NAME=sample\nAPP_PORT=8080\nAPI_TOKEN=" + fakeToken + "\n";
    }

    #region Public Methods
    public IReadOnlyList<string> Roots()
    {
        return roots;
    }

    public IEnumerable<(string Path, long Length)> Files(string root, CancellationToken cancellationToken)
    {
        return files.Where(file => file.Key.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)).Select(file => (file.Key, (long)file.Value.Length)).ToList();
    }

    public string? ReadText(string path, string root, int maximumBytes)
    {
        return files.TryGetValue(path, out string? text) ? text : null;
    }

    public Stream OpenFile(string path, string root)
    {
        if (!files.TryGetValue(path, out string? text))
            throw new FileNotFoundException(null, path);

        return new MemoryStream(Encoding.UTF8.GetBytes(text), false);
    }

    public string? Delete(string path, string root)
    {
        files.Remove(path);
        return null;
    }
    #endregion
}
