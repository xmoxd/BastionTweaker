using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.LargeFiles;

/// <summary>
/// Works out the Large files boundaries from this machine as it is now: its folders, its
/// fixed drives, the install folders its uninstall entries name and the games its launchers
/// report.
/// </summary>
public sealed class LargeFileBoundariesProvider : ILargeFileBoundariesSource
{
    #region Fields
    private readonly IStorageLocationsProvider locationsProvider;
    private readonly IUninstallRegistry uninstallRegistry;
    private readonly IEnumerable<IInstalledGameSource> gameSources;
    #endregion

    public LargeFileBoundariesProvider(IStorageLocationsProvider locationsProvider, IUninstallRegistry uninstallRegistry, IEnumerable<IInstalledGameSource> gameSources)
    {
        this.locationsProvider = locationsProvider;
        this.uninstallRegistry = uninstallRegistry;
        this.gameSources = gameSources;
    }

    #region Public Methods
    public LargeFileBoundaries GetBoundaries()
    {
        StorageLocations locations = locationsProvider.GetLocations(new StorageScanRequest());
        List<string> driveRoots = DriveInfo.GetDrives().Where(drive => drive.DriveType == DriveType.Fixed && drive.IsReady).Select(drive => drive.RootDirectory.FullName).ToList();
        List<InstalledGame> games = gameSources.SelectMany(source => source.GetGames(locations)).ToList();
        return LargeFileBoundaries.Create(locations, driveRoots, uninstallRegistry.ReadAll(), games);
    }
    #endregion
}
