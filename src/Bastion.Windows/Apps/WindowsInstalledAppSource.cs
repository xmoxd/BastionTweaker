using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Apps;

/// <summary>
/// Desktop apps from the Uninstall keys and Store apps from the package manager. An app
/// was last used when any program in its folder last ran. Folders shared by many apps,
/// such as Program Files itself, are never searched.
/// </summary>
public sealed class WindowsInstalledAppSource : IInstalledAppSource
{
    #region Constants
    private const string ProgramPattern = "*.exe";
    private const int MaxDepth = 2;
    private const int MaxPrograms = 200;
    #endregion

    #region Static Fields
    private static readonly string[] uninstallerPrefixes = ["unins", "uninst"];
    #endregion

    #region Fields
    private readonly IUninstallRegistry registry;
    private readonly IStorePackageSource packages;
    private readonly IProgramRunHistory history;
    private readonly HashSet<string> sharedFolders;
    #endregion

    public WindowsInstalledAppSource(IUninstallRegistry registry, IStorePackageSource packages, IProgramRunHistory history)
    {
        this.registry = registry;
        this.packages = packages;
        this.history = history;
        sharedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
            Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)),
            Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows)),
            Normalize(Environment.GetFolderPath(Environment.SpecialFolder.System)),
            Normalize(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
            Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
            Normalize(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
        };
    }

    #region Public Methods
    public IReadOnlyList<InstalledApp> ReadAll()
    {
        List<InstalledApp> apps = [];

        foreach (InstalledApp app in UninstallEntryReader.ToApps(registry.ReadAll()).Concat(packages.ReadAll()))
            apps.Add(app with { LastUsed = history.LastRunOf(ProgramsOf(app)) });

        return apps;
    }
    #endregion

    #region Private Methods
    private List<string> ProgramsOf(InstalledApp app)
    {
        string? folder = app.InstallLocation;

        if (string.IsNullOrEmpty(folder) && app.IconPath != null && app.IconPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            folder = Path.GetDirectoryName(app.IconPath);

        if (string.IsNullOrEmpty(folder) || !Path.IsPathFullyQualified(folder) || Path.GetPathRoot(folder) == Normalize(folder) + Path.DirectorySeparatorChar || sharedFolders.Contains(Normalize(folder)) || !Directory.Exists(folder))
            return [];

        try
        {
            EnumerationOptions options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = MaxDepth, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            return Directory.EnumerateFiles(folder, ProgramPattern, options)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(name => !uninstallerPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                .Take(MaxPrograms)
                .ToList();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }
    #endregion

    #region Static Methods
    private static string Normalize(string folder)
    {
        return folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
    #endregion
}
