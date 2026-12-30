using Bastion.Core.Constants;
using Bastion.Core.Enums;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports the Delivery Optimization cache, sized by measuring it and cleaned only by
/// Windows' own Delivery Optimization cleanup.
/// </summary>
public sealed class DeliveryOptimizationDetector : WindowsCleanupDetector
{
    #region Properties
    public override StorageCategory Category
    {
        get
        {
            return StorageCategory.DeliveryOptimizationFiles;
        }
    }

    protected override string ExplanationKey
    {
        get
        {
            return StorageExplanationKeys.DeliveryOptimization;
        }
    }
    #endregion

    public DeliveryOptimizationDetector(FolderMeasurer measurer) : base(measurer)
    {
    }
}
