using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace Bastion.Windows.Apps;

/// <summary>
/// The current user's app packages from Windows' package manager. Frameworks, resource
/// packages and packages signed as part of Windows are left out.
/// </summary>
public sealed class StorePackageSource : IStorePackageSource
{
    #region Constants
    private const string IdPrefix = "Store:";
    #endregion

    #region Public Methods
    public IReadOnlyList<InstalledApp> ReadAll()
    {
        List<InstalledApp> apps = [];

        try
        {
            PackageManager manager = new PackageManager();

            foreach (Package package in manager.FindPackagesForUser(string.Empty))
            {
                InstalledApp? app = ToApp(package);

                if (app != null)
                    apps.Add(app);
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return apps;
        }

        return apps;
    }
    #endregion

    #region Static Methods
    private static InstalledApp? ToApp(Package package)
    {
        try
        {
            if (package.IsFramework || package.IsResourcePackage || package.IsBundle || package.SignatureKind == PackageSignatureKind.System || package.SignatureKind == PackageSignatureKind.None)
                return null;

            string name = package.DisplayName?.Trim() ?? string.Empty;

            if (name.Length == 0)
                return null;

            PackageVersion version = package.Id.Version;
            string? location = package.InstalledPath;
            return new InstalledApp
            {
                Id = IdPrefix + package.Id.FamilyName,
                Name = name,
                Publisher = string.IsNullOrWhiteSpace(package.PublisherDisplayName) ? null : package.PublisherDisplayName.Trim(),
                Version = $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}",
                Kind = AppKind.Store,
                InstallLocation = location,
                InstalledOn = DateOnly.FromDateTime(package.InstalledDate.LocalDateTime),
                SizeBytes = FolderSize(location),
                IconPath = LogoPath(package),
                PackageFullName = package.Id.FullName
            };
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Runtime.InteropServices.COMException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// The package logo. Packages often ship it only in scaled files, such as
    /// StoreLogo.scale-200.png, so the largest of those stands in for a missing plain file.
    /// </summary>
    private static string? LogoPath(Package package)
    {
        Uri? logo = package.Logo;

        if (logo == null || !logo.IsFile)
            return null;

        string path = logo.LocalPath;

        if (File.Exists(path))
            return path;

        string? folder = Path.GetDirectoryName(path);

        if (folder == null || !Directory.Exists(folder))
            return null;

        string pattern = Path.GetFileNameWithoutExtension(path) + ".scale-*" + Path.GetExtension(path);
        return Directory.EnumerateFiles(folder, pattern).OrderByDescending(file => new FileInfo(file).Length).FirstOrDefault();
    }

    private static long? FolderSize(string? folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return null;

        EnumerationOptions options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        return new DirectoryInfo(folder).EnumerateFiles("*", options).Sum(file => file.Length);
    }
    #endregion
}
