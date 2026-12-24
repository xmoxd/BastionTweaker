namespace Bastion.Windows.Security;

/// <summary>
/// Moves Bastion's data from the old per-user folder, %LOCALAPPDATA%\Bastion, into the
/// trusted folder. Each top-level subfolder's plain files are copied in unless a file
/// with the same name is already there, then that subfolder is removed. Links are
/// skipped, never followed, and very large files are left behind.
///
/// The same folder now holds each person's vault, subscriptions and personal history,
/// which never move: the move can run again whenever its marker is gone, for instance
/// after the uninstaller removed the settings and history, and must leave them alone.
/// The folder itself is never removed.
/// </summary>
public static class LegacyDataMigration
{
    #region Constants
    private const long LargestMigratedFile = 64L * 1024 * 1024;
    private const int DeleteAttempts = 10;
    private const int DeleteRetryDelayMilliseconds = 100;
    #endregion

    #region Static Fields
    /// <summary>
    /// The folders in %LOCALAPPDATA%\Bastion that belong to the person, not to the old data.
    /// </summary>
    public static readonly IReadOnlyList<string> PersonalFolderNames = ["Vault", "Subscriptions", "History"];
    #endregion

    #region Static Methods
    /// <summary>
    /// <paramref name="verifyFolder"/> checks each target folder before anything is
    /// written to it.
    /// </summary>
    public static int Move(string legacyRoot, string targetRoot, Action<string> verifyFolder)
    {
        if (!Directory.Exists(legacyRoot) || TrustedDataFolder.IsLink(legacyRoot))
            return 0;

        int copied = 0;

        foreach (string legacyFolder in Directory.EnumerateDirectories(legacyRoot))
        {
            string name = Path.GetFileName(legacyFolder);

            if (TrustedDataFolder.IsLink(legacyFolder) || PersonalFolderNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                continue;

            string target = Path.Join(targetRoot, name);
            Directory.CreateDirectory(target);
            verifyFolder(target);
            copied += CopyPlainFiles(legacyFolder, target);
            RemoveLegacyFolder(legacyFolder);
        }

        return copied;
    }

    /// <summary>
    /// A recursive delete removes links without entering them. A folder something else
    /// still has open is retried briefly and otherwise left behind: the data is already
    /// copied and the move is never repeated.
    /// </summary>
    private static void RemoveLegacyFolder(string legacyFolder)
    {
        for (int attempt = 1; attempt <= DeleteAttempts; attempt++)
        {
            try
            {
                Directory.Delete(legacyFolder, true);
                return;
            }
            catch (IOException) when (attempt < DeleteAttempts)
            {
                Thread.Sleep(DeleteRetryDelayMilliseconds);
            }
            catch (UnauthorizedAccessException) when (attempt < DeleteAttempts)
            {
                Thread.Sleep(DeleteRetryDelayMilliseconds);
            }
            catch (IOException)
            {
                return;
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
        }
    }

    private static int CopyPlainFiles(string source, string target)
    {
        int copied = 0;

        foreach (string file in Directory.EnumerateFiles(source))
        {
            FileInfo info = new FileInfo(file);

            if (TrustedDataFolder.IsLink(file) || info.Length > LargestMigratedFile)
                continue;

            string destination = Path.Join(target, info.Name);

            if (File.Exists(destination))
                continue;

            File.Copy(file, destination);
            copied++;
        }

        return copied;
    }
    #endregion
}
