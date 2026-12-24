using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports the temporary folder of the account running Bastion.
/// </summary>
public sealed class TemporaryFilesDetector : TemporaryFolderDetector
{
    #region Properties
    public override StorageCategory Category
    {
        get
        {
            return StorageCategory.TemporaryFiles;
        }
    }
    #endregion

    public TemporaryFilesDetector(FolderMeasurer measurer) : base(measurer)
    {
    }

    #region Override Methods
    protected override IEnumerable<TemporaryFolder> GetFolders(StorageLocations locations)
    {
        string? folder = CleanRules.GetCurrentUserTempFolder(locations);

        if (folder == null)
            return [];

        string? userName = locations.UserProfiles.FirstOrDefault(profile => StoragePath.IsSameOrInside(folder, profile.ProfilePath))?.UserName;
        return [new TemporaryFolder(folder, StorageExplanationKeys.UserTemp, userName)];
    }
    #endregion
}
