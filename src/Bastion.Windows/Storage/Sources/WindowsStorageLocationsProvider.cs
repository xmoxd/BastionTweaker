using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Microsoft.Win32;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Resolves the storage locations of this machine from known folders, environment
/// variables and the registry. User profiles come from the registry's ProfileList, so
/// every account is covered, not only the one running the scan. Folders that do not
/// exist are left out, except build roots the caller named.
/// </summary>
public sealed class WindowsStorageLocationsProvider : IStorageLocationsProvider
{
    #region Constants
    private const string ProfileListKeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";
    private const string UserSidPrefix = "S-1-5-21-";
    private const string ProfileImagePathValue = "ProfileImagePath";
    private const string WindowsKitsKeyPath = @"SOFTWARE\Microsoft\Windows Kits\Installed Roots";
    private const string SteamUserKeyPath = @"Software\Valve\Steam";
    private const string SteamMachineKeyPath = @"SOFTWARE\Valve\Steam";
    #endregion

    #region Public Methods
    public StorageLocations GetLocations(StorageScanRequest request)
    {
        string windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string systemDrive = Path.GetPathRoot(windowsDirectory) ?? windowsDirectory;
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        List<UserProfileLocation> profiles = GetUserProfiles();

        return new StorageLocations
        {
            SystemDrive = systemDrive,
            WindowsDirectory = windowsDirectory,
            ProgramFiles = programFiles,
            ProgramFilesX86 = programFilesX86,
            ProgramData = programData,
            CurrentUserProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UserProfiles = profiles,
            BuildRoots = request.BuildRoots.Count > 0 ? StoragePath.DistinctPaths(request.BuildRoots) : Existing(profiles.Select(profile => Path.Join(profile.ProfilePath, "source"))),
            DotNetRoots = Existing([Environment.GetEnvironmentVariable("DOTNET_ROOT"), Path.Join(programFiles, "dotnet"), Path.Join(programFilesX86, "dotnet")]),
            WindowsKitsRoots = Existing(
            [
                RegistryValues.ReadString(RegistryHive.LocalMachine, RegistryView.Registry32, WindowsKitsKeyPath, "KitsRoot10"),
                Path.Join(programFilesX86, @"Windows Kits\10"),
                Path.Join(programFiles, @"Windows Kits\10")
            ]),
            AndroidSdkRoots = Existing(GetAndroidSdkRoots(profiles, programFilesX86)),
            AndroidDeviceHomes = Existing(GetAndroidDeviceHomes(profiles)),
            SteamRoots = Existing(
            [
                RegistryValues.ReadString(RegistryHive.CurrentUser, RegistryView.Registry64, SteamUserKeyPath, "SteamPath")?.Replace('/', '\\'),
                RegistryValues.ReadString(RegistryHive.LocalMachine, RegistryView.Registry32, SteamMachineKeyPath, "InstallPath"),
                Path.Join(programFilesX86, "Steam")
            ]),
            EpicManifestFolders = Existing([Path.Join(programData, @"Epic\EpicGamesLauncher\Data\Manifests")]),
            XboxGamesRoots = Existing([Path.Join(systemDrive, "XboxGames")])
        };
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads every real user profile (S-1-5-21 accounts) from the registry. The profile of
    /// the account running the scan uses its actual local application data folder, which
    /// may be redirected; other profiles use the default AppData\Local.
    /// </summary>
    private static List<UserProfileLocation> GetUserProfiles()
    {
        string currentProfile = StoragePath.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        string currentLocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        List<string> profilePaths = [currentProfile];

        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (RegistryKey? profileList = baseKey.OpenSubKey(ProfileListKeyPath))
        {
            foreach (string sid in profileList?.GetSubKeyNames() ?? [])
            {
                if (!sid.StartsWith(UserSidPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                using RegistryKey? profileKey = profileList!.OpenSubKey(sid);

                if (profileKey?.GetValue(ProfileImagePathValue) is string profilePath && !string.IsNullOrWhiteSpace(profilePath))
                    profilePaths.Add(Environment.ExpandEnvironmentVariables(profilePath));
            }
        }

        return Existing(profilePaths)
            .Select(profilePath => new UserProfileLocation
            {
                UserName = Path.GetFileName(profilePath),
                ProfilePath = profilePath,
                LocalAppDataPath = string.Equals(profilePath, currentProfile, StringComparison.OrdinalIgnoreCase) ? currentLocalAppData : Path.Join(profilePath, @"AppData\Local")
            })
            .ToList();
    }

    private static List<string?> GetAndroidSdkRoots(List<UserProfileLocation> profiles, string programFilesX86)
    {
        List<string?> roots = [Environment.GetEnvironmentVariable("ANDROID_HOME"), Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT")];
        roots.AddRange(profiles.Select(profile => Path.Join(profile.LocalAppDataPath, @"Android\Sdk")));
        roots.Add(Path.Join(programFilesX86, @"Android\android-sdk"));
        return roots;
    }

    private static List<string?> GetAndroidDeviceHomes(List<UserProfileLocation> profiles)
    {
        string? userHome = Environment.GetEnvironmentVariable("ANDROID_USER_HOME");
        string? sdkHome = Environment.GetEnvironmentVariable("ANDROID_SDK_HOME");
        List<string?> homes =
        [
            Environment.GetEnvironmentVariable("ANDROID_AVD_HOME"),
            userHome == null ? null : Path.Join(userHome, "avd"),
            sdkHome == null ? null : Path.Join(sdkHome, @".android\avd")
        ];
        homes.AddRange(profiles.Select(profile => Path.Join(profile.ProfilePath, @".android\avd")));
        return homes;
    }

    private static List<string> Existing(IEnumerable<string?> folders)
    {
        return StoragePath.DistinctPaths(folders.Where(folder => !string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder))).Where(Directory.Exists).ToList();
    }
    #endregion
}
