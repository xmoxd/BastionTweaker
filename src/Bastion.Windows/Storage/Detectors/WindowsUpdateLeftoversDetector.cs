using Bastion.Core.Constants;
using Bastion.Core.Enums;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports Windows Update leftovers, sized by the SoftwareDistribution\Download folder and
/// cleaned only by Windows' own Update Cleanup. Bastion never deletes SoftwareDistribution.
/// </summary>
public sealed class WindowsUpdateLeftoversDetector : WindowsCleanupDetector
{
    #region Properties
    public override StorageCategory Category
    {
        get
        {
            return StorageCategory.WindowsUpdateLeftovers;
        }
    }

    protected override string ExplanationKey
    {
        get
        {
            return StorageExplanationKeys.WindowsUpdateLeftovers;
        }
    }
    #endregion

    public WindowsUpdateLeftoversDetector(FolderMeasurer measurer) : base(measurer)
    {
    }
}
