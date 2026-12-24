using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// Where things are on the fictional PC: Windows on C:, one user named alex with source
/// code under source\repos, and no folders excluded automatically.
/// </summary>
public sealed class SampleLocations : IStorageLocationsProvider, IAutomaticExclusionSource
{
    #region Public Methods
    public StorageLocations GetLocations(StorageScanRequest request)
    {
        return new StorageLocations
        {
            SystemDrive = @"C:\",
            WindowsDirectory = @"C:\Windows",
            ProgramFiles = @"C:\Program Files",
            ProgramFilesX86 = @"C:\Program Files (x86)",
            ProgramData = @"C:\ProgramData",
            CurrentUserProfilePath = @"C:\Users\alex",
            UserProfiles = [new UserProfileLocation { UserName = "alex", ProfilePath = @"C:\Users\alex", LocalAppDataPath = @"C:\Users\alex\AppData\Local" }],
            BuildRoots = [@"C:\Users\alex\source\repos"]
        };
    }

    public Task<IReadOnlyList<string>> GetExclusionsAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<string>>([]);
    }
    #endregion
}
