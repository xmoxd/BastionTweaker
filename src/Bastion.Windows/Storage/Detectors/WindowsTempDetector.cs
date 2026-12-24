using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports Windows' own temporary folder, Windows\Temp.
/// </summary>
public sealed class WindowsTempDetector : TemporaryFolderDetector
{
    #region Properties
    public override StorageCategory Category
    {
        get
        {
            return StorageCategory.WindowsTemporaryFiles;
        }
    }
    #endregion

    public WindowsTempDetector(FolderMeasurer measurer) : base(measurer)
    {
    }

    #region Override Methods
    protected override IEnumerable<TemporaryFolder> GetFolders(StorageLocations locations)
    {
        return [new TemporaryFolder(CleanRules.GetWindowsTempFolder(locations), StorageExplanationKeys.WindowsTemp, null)];
    }
    #endregion
}
