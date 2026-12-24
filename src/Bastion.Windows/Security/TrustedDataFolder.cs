using System.Security.AccessControl;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Security;

/// <summary>
/// Bastion's data folder: %ProgramData%\Bastion Tweaker, which only administrators and
/// SYSTEM can change. Everything an elevated run reads back and acts on lives here: tweak
/// state, the journals used for undo, settings, exclusions and saved plans.
///
/// Flow on first use in a process: create the folder with its administrators-only access
/// list if it is missing → check the owner and access list of the folder → refuse with
/// <see cref="TrustedStorageException"/> if anyone else can change it → move data from
/// the old %LOCALAPPDATA%\Bastion once. Every subfolder is checked the same way before
/// it is handed out. A process without administrator rights may read the folder but
/// never creates it.
/// </summary>
public sealed class TrustedDataFolder : IAppDataFolder
{
    #region Constants
    public const string ProductFolderName = "Bastion Tweaker";
    private const string LegacyFolderName = "Bastion";
    private const string MigratedMarkerName = "migrated-from-local-app-data";
    #endregion

    #region Fields
    private readonly string root;
    private readonly string? legacyRoot;
    private readonly IElevationService elevationService;
    private readonly Lock gate = new Lock();
    private bool isVerified;
    #endregion

    #region Properties
    public string Root
    {
        get
        {
            return root;
        }
    }
    #endregion

    public TrustedDataFolder(IElevationService elevationService) : this(DefaultRoot(), DefaultLegacyRoot(), elevationService)
    {
    }

    public TrustedDataFolder(string root, string? legacyRoot, IElevationService elevationService)
    {
        this.root = root;
        this.legacyRoot = legacyRoot;
        this.elevationService = elevationService;
    }

    #region Public Methods
    /// <summary>
    /// Creates and checks the folder now, as the app does on every start, so a folder
    /// others can change stops the app before anything is read from it.
    /// </summary>
    public void CheckNow()
    {
        EnsureRoot();
    }

    /// <summary>
    /// The folder for a store, such as "settings" or "journal\startup": plain names only,
    /// one or more levels deep. Each level is checked the same way as the root.
    /// </summary>
    public string GetFolder(string name)
    {
        string[] segments = name.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);

        if (segments.Any(segment => !IsPlainName(segment)))
            throw new ArgumentException("A data folder name is made of plain folder names.", nameof(name));

        bool canWrite = EnsureRoot();
        string path = root;

        foreach (string segment in segments)
        {
            path = Path.Join(path, segment);

            if (Directory.Exists(path))
            {
                Verify(path);
                continue;
            }

            // Without administrator rights nothing is created; the stores treat a missing
            // folder as empty.
            if (!canWrite)
                return Path.Join(root, Path.Join(segments));

            Directory.CreateDirectory(path);
            Verify(path);
        }

        return path;
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Creates and checks the root once per process. Returns whether this process may write.
    /// </summary>
    private bool EnsureRoot()
    {
        bool canWrite = elevationService.IsProcessElevated();

        lock (gate)
        {
            if (isVerified)
                return canWrite;

            if (!Directory.Exists(root))
            {
                if (!canWrite)
                    return false;

                DirectoryInfo directory = new DirectoryInfo(root);
                directory.Create(AdministratorsOnlyPolicy.CreateSecurity());
            }

            Verify(root);

            if (canWrite)
                MigrateLegacyData();

            isVerified = true;
            return canWrite;
        }
    }

    private void MigrateLegacyData()
    {
        string marker = Path.Join(root, MigratedMarkerName);

        if (File.Exists(marker))
            return;

        if (legacyRoot != null)
            LegacyDataMigration.Move(legacyRoot, root, Verify);

        File.WriteAllText(marker, string.Empty);
    }
    #endregion

    #region Static Methods
    private static bool IsPlainName(string segment)
    {
        return segment.Length > 0 && !string.Equals(segment, ".", StringComparison.Ordinal) && !string.Equals(segment, "..", StringComparison.Ordinal) && segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    /// <summary>
    /// Throws <see cref="TrustedStorageException"/> unless the folder is a real folder, not
    /// a link, and only administrators and SYSTEM can change it.
    /// </summary>
    public static void Verify(string path)
    {
        if (IsLink(path))
            throw new TrustedStorageException(path, "It is a link to somewhere else.");

        DirectorySecurity security = new DirectoryInfo(path).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
        string? problem = AdministratorsOnlyPolicy.FindProblem(security);

        if (problem != null)
            throw new TrustedStorageException(path, problem);
    }

    internal static bool IsLink(string path)
    {
        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }

    private static string DefaultRoot()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ProductFolderName);
    }

    private static string DefaultLegacyRoot()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyFolderName);
    }
    #endregion
}
