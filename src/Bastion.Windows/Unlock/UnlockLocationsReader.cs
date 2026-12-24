using System.Management;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Security;

namespace Bastion.Windows.Unlock;

/// <summary>
/// Reads the places the unlock policy protects: the Windows folder, both Program Files
/// folders, the cleaner's protected folders, Bastion's own folders and the folders of the
/// antivirus products Windows Security Center knows.
/// </summary>
public static class UnlockLocationsReader
{
    #region Static Methods
    public static UnlockLocations Read(IStorageLocationsProvider locationsProvider, IInstallLocation installLocation)
    {
        StorageLocations locations = locationsProvider.GetLocations(new StorageScanRequest());
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        return new UnlockLocations
        {
            WindowsDirectory = locations.WindowsDirectory,
            ProgramFilesFolders = StoragePath.DistinctPaths([locations.ProgramFiles, locations.ProgramFilesX86, Environment.GetEnvironmentVariable("ProgramW6432")]),
            ProtectedFolders = new ProtectedStoragePolicy(locations).Folders,
            BastionFolders = StoragePath.DistinctPaths([Path.Join(programData, TrustedDataFolder.ProductFolderName), installLocation.InstalledFolder, AppContext.BaseDirectory]),
            BastionProcessId = Environment.ProcessId,
            AntivirusFolders = StoragePath.DistinctPaths(ReadAntivirusFolders().Append(Path.Join(programFiles, "Windows Defender")).Append(Path.Join(programData, "Microsoft", "Windows Defender")))
        };
    }

    private static List<string?> ReadAntivirusFolders()
    {
        List<string?> folders = [];

        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT pathToSignedProductExe, pathToSignedReportingExe FROM AntiVirusProduct");

            foreach (ManagementBaseObject product in searcher.Get())
            {
                using (product)
                {
                    folders.Add(FolderOf(product["pathToSignedProductExe"] as string));
                    folders.Add(FolderOf(product["pathToSignedReportingExe"] as string));
                }
            }
        }
        catch (ManagementException)
        {
            // Security Center is not available, as on Windows Server; the known names still apply.
        }

        return folders;
    }

    private static string? FolderOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        string expanded = Environment.ExpandEnvironmentVariables(path.Trim('"'));

        // Windows Defender reports windowsdefender:// links, not paths.
        if (expanded.Contains("://", StringComparison.Ordinal) || !Path.IsPathFullyQualified(expanded))
            return null;

        return Path.GetDirectoryName(expanded);
    }
    #endregion
}
