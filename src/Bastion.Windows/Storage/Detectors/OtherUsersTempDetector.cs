using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports the temporary folders of the other accounts on this computer. Reading them
/// needs administrator rights; without them each becomes an issue.
/// </summary>
public sealed class OtherUsersTempDetector : TemporaryFolderDetector
{
    #region Properties
    public override StorageCategory Category
    {
        get
        {
            return StorageCategory.OtherUsersTemporaryFiles;
        }
    }
    #endregion

    public OtherUsersTempDetector(FolderMeasurer measurer) : base(measurer)
    {
    }

    #region Override Methods
    protected override IEnumerable<TemporaryFolder> GetFolders(StorageLocations locations)
    {
        foreach (string folder in CleanRules.GetOtherUsersTempFolders(locations))
        {
            string? userName = locations.UserProfiles.FirstOrDefault(profile => StoragePath.IsSameOrInside(folder, profile.ProfilePath))?.UserName;
            yield return new TemporaryFolder(folder, StorageExplanationKeys.OtherUserTemp, userName);
        }
    }
    #endregion
}
