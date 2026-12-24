namespace Bastion.Core.Models;

/// <summary>
/// Every place the storage detectors look, resolved once per scan. The Windows
/// provider fills it from the environment and the registry; tests point it at a
/// temporary folder instead. Lists hold only folders worth checking and contain no
/// duplicates, but a listed folder may not exist.
/// </summary>
public sealed record StorageLocations
{
    #region Properties
    /// <summary>
    /// Root of the drive Windows runs from, such as C:\.
    /// </summary>
    public required string SystemDrive { get; init; }

    /// <summary>
    /// The Windows folder, such as C:\Windows.
    /// </summary>
    public required string WindowsDirectory { get; init; }

    /// <summary>
    /// The 64-bit program files folder.
    /// </summary>
    public required string ProgramFiles { get; init; }

    /// <summary>
    /// The 32-bit program files folder.
    /// </summary>
    public required string ProgramFilesX86 { get; init; }

    /// <summary>
    /// The folder for data shared by all users, such as C:\ProgramData.
    /// </summary>
    public required string ProgramData { get; init; }

    /// <summary>
    /// The profile of the account running Bastion, or null when it is unknown. Cleaning
    /// touches only this account's temporary files.
    /// </summary>
    public string? CurrentUserProfilePath { get; init; }

    /// <summary>
    /// Every real user profile on the machine, not service profiles.
    /// </summary>
    public IReadOnlyList<UserProfileLocation> UserProfiles { get; init; } = [];

    /// <summary>
    /// Folders searched for bin and obj folders beside project files.
    /// </summary>
    public IReadOnlyList<string> BuildRoots { get; init; } = [];

    /// <summary>
    /// .NET installation folders that hold "sdk" and "packs".
    /// </summary>
    public IReadOnlyList<string> DotNetRoots { get; init; } = [];

    /// <summary>
    /// Windows SDK roots, such as C:\Program Files (x86)\Windows Kits\10.
    /// </summary>
    public IReadOnlyList<string> WindowsKitsRoots { get; init; } = [];

    /// <summary>
    /// Android SDK folders that may hold "system-images".
    /// </summary>
    public IReadOnlyList<string> AndroidSdkRoots { get; init; } = [];

    /// <summary>
    /// Folders that hold Android emulator devices (*.avd).
    /// </summary>
    public IReadOnlyList<string> AndroidDeviceHomes { get; init; } = [];

    /// <summary>
    /// Steam installation folders, which list the Steam libraries.
    /// </summary>
    public IReadOnlyList<string> SteamRoots { get; init; } = [];

    /// <summary>
    /// Folders holding Epic Games Launcher install manifests (*.item).
    /// </summary>
    public IReadOnlyList<string> EpicManifestFolders { get; init; } = [];

    /// <summary>
    /// Folders the Xbox app installs games into, such as C:\XboxGames.
    /// </summary>
    public IReadOnlyList<string> XboxGamesRoots { get; init; } = [];
    #endregion
}
