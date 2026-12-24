namespace Bastion.Windows.Install;

/// <summary>
/// Checks a folder against a build's file list: every listed file is there, is a plain
/// file and has the listed SHA-256, and the folder holds nothing else but the uninstaller
/// the setup program writes, Uninstall\unins000.exe with its .dat and .msg files.
/// </summary>
public static class PackageVerifier
{
    #region Constants
    public const string UninstallFolderName = "Uninstall";
    private const string UninstallerPrefix = "unins";
    private const int UninstallerNumberLength = 3;
    #endregion

    #region Static Fields
    private static readonly string[] uninstallerExtensions = [".exe", ".dat", ".msg"];
    #endregion

    #region Static Methods
    /// <summary>
    /// Null when the folder matches; otherwise the first problem, naming the file.
    /// </summary>
    public static string? FindMismatch(string folder, IntegrityManifest manifest)
    {
        foreach (KeyValuePair<string, string> file in manifest.Files.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            string path = Path.Join(folder, file.Key);
            FileInfo info = new FileInfo(path);

            if (!info.Exists)
                return $"{file.Key} is missing.";

            if (info.LinkTarget != null || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return $"{file.Key} is a link.";

            if (!string.Equals(IntegrityManifest.HashFile(path), file.Value, StringComparison.OrdinalIgnoreCase))
                return $"{file.Key} does not match this build.";
        }

        System.IO.EnumerationOptions options = new System.IO.EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };

        foreach (string path in Directory.EnumerateFileSystemEntries(folder, "*", options))
        {
            string relativePath = Path.GetRelativePath(folder, path);

            if (File.Exists(path) && !manifest.Files.ContainsKey(relativePath) && !IsUninstallerFile(relativePath))
                return $"{relativePath} is not part of this build.";

            if (File.Exists(path) && IsUninstallerFile(relativePath) && (new FileInfo(path).LinkTarget != null || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)))
                return $"{relativePath} is a link.";

            if (Directory.Exists(path) && new DirectoryInfo(path).LinkTarget != null)
                return $"{relativePath} is a link.";
        }

        return null;
    }

    /// <summary>
    /// True for the setup program's uninstaller: unins, three digits and .exe, .dat or
    /// .msg, directly inside the Uninstall folder.
    /// </summary>
    public static bool IsUninstallerFile(string relativePath)
    {
        string[] parts = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (parts.Length != 2 || !string.Equals(parts[0], UninstallFolderName, StringComparison.OrdinalIgnoreCase))
            return false;

        string name = Path.GetFileNameWithoutExtension(parts[1]);
        string extension = Path.GetExtension(parts[1]);

        if (!uninstallerExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            return false;

        if (name.Length != UninstallerPrefix.Length + UninstallerNumberLength || !name.StartsWith(UninstallerPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        return name[UninstallerPrefix.Length..].All(char.IsAsciiDigit);
    }
    #endregion
}
