using System.Reflection;
using System.Security.Cryptography;

namespace Bastion.Windows.Install;

/// <summary>
/// The SHA-256 of every file of this build, embedded in the app at build time
/// (tools/publish.ps1 writes it; Bastion.App.csproj embeds it). The app's own assembly
/// cannot list its own hash, so it is hashed when the app starts and added here.
/// Lines read "&lt;sha256&gt;  &lt;relative path&gt;", as sha256sum writes them.
/// </summary>
public sealed class IntegrityManifest
{
    #region Constants
    public const string ResourceName = "Bastion.Integrity.txt";
    private const string Separator = "  ";
    private const int HashLength = 64;
    #endregion

    #region Properties
    /// <summary>
    /// The running app's list, with its own assembly, once <see cref="CaptureRunningApp"/>
    /// has run; null for a build without one, such as a developer build.
    /// </summary>
    public static IntegrityManifest? Running { get; private set; }

    /// <summary>
    /// Relative path to lower-case SHA-256, compared without regard to case.
    /// </summary>
    public IReadOnlyDictionary<string, string> Files { get; }
    #endregion

    public IntegrityManifest(IReadOnlyDictionary<string, string> files)
    {
        Files = files;
    }

    #region Static Methods
    /// <summary>
    /// Reads the list embedded in the entry assembly and hashes the entry assembly itself.
    /// Call once, as the app starts.
    /// </summary>
    public static void CaptureRunningApp()
    {
        Assembly? entry = Assembly.GetEntryAssembly();

        if (entry == null || string.IsNullOrEmpty(entry.Location))
            return;

        using Stream? resource = entry.GetManifestResourceStream(ResourceName);

        if (resource == null)
            return;

        using StreamReader reader = new StreamReader(resource);
        IntegrityManifest? embedded = Parse(reader.ReadToEnd());

        if (embedded == null)
            return;

        Dictionary<string, string> files = new Dictionary<string, string>(embedded.Files, StringComparer.OrdinalIgnoreCase)
        {
            [Path.GetFileName(entry.Location)] = HashFile(entry.Location)
        };

        Running = new IntegrityManifest(files);
    }

    /// <summary>
    /// Null when the text is not a well-formed list or names a path that could leave the
    /// folder it is installed into.
    /// </summary>
    public static IntegrityManifest? Parse(string text)
    {
        Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');

            if (line.Length == 0)
                continue;

            int separator = line.IndexOf(Separator, StringComparison.Ordinal);

            if (separator != HashLength)
                return null;

            string hash = line[..separator].ToLowerInvariant();
            string relativePath = line[(separator + Separator.Length)..].Replace('/', '\\');

            if (!hash.All(Uri.IsHexDigit) || !IsSafeRelativePath(relativePath) || !files.TryAdd(relativePath, hash))
                return null;
        }

        return files.Count == 0 ? null : new IntegrityManifest(files);
    }

    public static string HashFile(string path)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>
    /// A path inside the folder: not rooted, no drive or stream separator, no "." or ".."
    /// part and no empty part.
    /// </summary>
    public static bool IsSafeRelativePath(string relativePath)
    {
        if (relativePath.Length == 0 || Path.IsPathRooted(relativePath) || relativePath.Contains(':', StringComparison.Ordinal))
            return false;

        return relativePath.Split('\\').All(part => part.Length > 0 && part != "." && part != ".." && part.Trim().Length == part.Length);
    }
    #endregion
}
