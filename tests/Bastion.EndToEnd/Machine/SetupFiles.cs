using System.Diagnostics;
using System.Security.Cryptography;
using Bastion.EndToEnd.Running;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// The setup programs the host copied in from the CI build: this commit's for x64 and
/// ARM64 and an older one built from the same code, with the versions the build recorded. The host checked the build's artifact against the digest
/// GitHub recorded before copying; <see cref="Problems"/> checks the files and versions
/// again here before any of them runs.
/// </summary>
public sealed class SetupFiles
{
    #region Constants
    private const string VersionNote = "version.txt";
    private const string ProductName = "Bastion Tweaker";
    private const string Publisher = "xmoxd";
    #endregion

    #region Properties
    public string Folder { get; }

    public string Version { get; }

    public string Older { get; }


    public string Current
    {
        get
        {
            return Path.Join(Folder, $"BastionTweaker-{Version}-setup-x64.exe");
        }
    }

    public string CurrentArm64
    {
        get
        {
            return Path.Join(Folder, $"BastionTweaker-{Version}-setup-arm64.exe");
        }
    }

    public string OlderSetup
    {
        get
        {
            return Path.Join(Folder, $"BastionTweaker-{Older}-setup-x64.exe");
        }
    }

    #endregion

    private SetupFiles(string folder, string version, string older)
    {
        Folder = folder;
        Version = version;
        Older = older;
    }

    #region Public Methods
    /// <summary>
    /// What is wrong with the files: one that is missing, one the build did not record, or a
    /// setup program that does not say the version, name and publisher it should. Empty when
    /// all is well.
    /// </summary>
    public IReadOnlyList<string> Problems()
    {
        List<string> problems = [];
        string[] expected = [Current, CurrentArm64, OlderSetup, Path.Join(Folder, VersionNote), Path.Join(Folder, "older.txt")];

        foreach (string file in Directory.EnumerateFiles(Folder))
        {
            if (!expected.Contains(file, StringComparer.OrdinalIgnoreCase))
                problems.Add($"{Path.GetFileName(file)} is not a file the build recorded.");
        }

        foreach (string file in expected)
        {
            if (!File.Exists(file))
                problems.Add($"{Path.GetFileName(file)} is missing.");
        }

        foreach ((string path, string version) in new[] { (Current, Version), (CurrentArm64, Version), (OlderSetup, Older) })
        {
            if (!File.Exists(path))
                continue;

            FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);

            if (!string.Equals(Unpadded(info.ProductVersion), version, StringComparison.Ordinal))
                problems.Add($"{Path.GetFileName(path)} says version {Unpadded(info.ProductVersion)}, not {version}.");

            if (!string.Equals(Unpadded(info.ProductName), ProductName, StringComparison.Ordinal) || !string.Equals(Unpadded(info.CompanyName), Publisher, StringComparison.Ordinal))
                problems.Add($"{Path.GetFileName(path)} says it is {Unpadded(info.ProductName)} by {Unpadded(info.CompanyName)}.");
        }

        return problems;
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The files the host copied in, or null when the run was started without -Setup.
    /// </summary>
    public static SetupFiles? Find(RunPaths paths)
    {
        string folder = Path.Join(paths.Root, "setup");

        if (!File.Exists(Path.Join(folder, VersionNote)))
            return null;

        return new SetupFiles(folder, Note(folder, VersionNote), Note(folder, "older.txt"));
    }

    /// <summary>
    /// A string from a version resource without the spaces Inno Setup pads it with.
    /// </summary>
    public static string Unpadded(string? value)
    {
        return (value ?? string.Empty).Trim(' ', '\0');
    }

    public static string Sha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string Note(string folder, string name)
    {
        string path = Path.Join(folder, name);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
    }
    #endregion
}
