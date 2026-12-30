using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports what the Recycle Bin holds, on every drive, as Windows counts it. It is for
/// review: emptying it is only ever done when a person ticks it.
/// </summary>
public sealed class RecycleBinDetector : IStorageDetector
{
    #region Constants
    private const string ItemCountFact = "itemCount";
    #endregion

    #region Fields
    private readonly IRecycleBin recycleBin;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.RecycleBin;
        }
    }
    #endregion

    public RecycleBinDetector(IRecycleBin recycleBin)
    {
        this.recycleBin = recycleBin;
    }

    #region Public Methods
    public Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        RecycleBinUsage? usage = recycleBin.Query();

        if (usage == null || usage.ItemCount == 0)
            return Task.FromResult(new StorageDetectorResult());

        StorageFinding finding = new StorageFinding
        {
            Category = Category,
            Path = CleanRules.GetRecycleBinPath(locations),
            SizeOnDisk = usage.Size,
            LogicalSize = usage.Size,
            Safety = StorageSafety.Review,
            ExplanationKey = StorageExplanationKeys.RecycleBin,
            Action = StorageAction.Delete,
            Facts = new StorageFacts().Add(ItemCountFact, usage.ItemCount).Build()
        };

        return Task.FromResult(new StorageDetectorResult { Findings = [finding] });
    }
    #endregion
}
