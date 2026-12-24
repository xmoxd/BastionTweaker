using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// The folders Bastion must never clean (Windows\Installer, ProgramData\Package Cache
/// and the component store, WinSxS) and the rule that keeps findings away from them.
///
/// Any finding whose path is one of these folders, lies inside one, or contains one is
/// marked protected and loses its action, whichever detector produced it. The single
/// exception is the component store finding, whose compact action means running
/// Windows' own component cleanup, the supported way to shrink WinSxS.
/// </summary>
public sealed class ProtectedStoragePolicy
{
    #region Constants
    private const string InstallerFolderName = "Installer";
    private const string PackageCacheFolderName = "Package Cache";
    private const string ComponentStoreFolderName = "WinSxS";
    private const string ProtectedFolderFact = "protectedFolder";
    #endregion

    #region Fields
    private readonly List<ProtectedFolder> folders;
    private readonly string componentStorePath;
    #endregion

    #region Properties
    /// <summary>
    /// The protected folders for the scanned machine.
    /// </summary>
    public IReadOnlyList<ProtectedFolder> Folders
    {
        get
        {
            return folders;
        }
    }
    #endregion

    public ProtectedStoragePolicy(StorageLocations locations)
    {
        componentStorePath = StoragePath.Normalize(Path.Combine(locations.WindowsDirectory, ComponentStoreFolderName));
        folders =
        [
            new ProtectedFolder { Path = StoragePath.Normalize(Path.Combine(locations.WindowsDirectory, InstallerFolderName)), ExplanationKey = StorageExplanationKeys.ProtectedInstaller },
            new ProtectedFolder { Path = StoragePath.Normalize(Path.Combine(locations.ProgramData, PackageCacheFolderName)), ExplanationKey = StorageExplanationKeys.ProtectedPackageCache },
            new ProtectedFolder { Path = componentStorePath, ExplanationKey = StorageExplanationKeys.ProtectedComponentStore }
        ];
    }

    #region Public Methods
    /// <summary>
    /// Returns the protected folder that the path is, lies inside or contains, or null
    /// when the path is clear of all of them.
    /// </summary>
    public ProtectedFolder? FindOverlap(string path)
    {
        return folders.FirstOrDefault(folder => StoragePath.Overlaps(path, folder.Path));
    }

    /// <summary>
    /// Returns the finding unchanged when it is allowed, or a protected copy without an
    /// action when it would touch a protected folder. A finding a detector already marked
    /// protected never keeps an action either.
    /// </summary>
    public StorageFinding Enforce(StorageFinding finding)
    {
        if (finding.Action == StorageAction.None)
            return finding;

        if (finding.Safety == StorageSafety.Protected)
            return finding with { Action = StorageAction.None };

        ProtectedFolder? folder = FindOverlap(finding.Path);

        if (folder == null)
            return finding;

        if (IsComponentCleanup(finding))
            return finding;

        Dictionary<string, string> facts = new Dictionary<string, string>(finding.Facts, StringComparer.Ordinal);
        facts[ProtectedFolderFact] = folder.Path;

        return finding with
        {
            Safety = StorageSafety.Protected,
            Action = StorageAction.None,
            ExplanationKey = StorageExplanationKeys.ProtectedOverlap,
            Facts = facts
        };
    }
    #endregion

    #region Private Methods
    private bool IsComponentCleanup(StorageFinding finding)
    {
        return finding.Category == StorageCategory.ComponentStore
            && finding.Action == StorageAction.Compact
            && string.Equals(StoragePath.Normalize(finding.Path), componentStorePath, StringComparison.OrdinalIgnoreCase);
    }
    #endregion
}
