using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A detector that never finishes and ignores cancellation, to check that a scan still
/// stops when asked.
/// </summary>
public sealed class StallingStorageDetector : IStorageDetector
{
    #region Properties
    public StorageCategory Category { get; }
    #endregion

    public StallingStorageDetector(StorageCategory category)
    {
        Category = category;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, CancellationToken.None);
        return new StorageDetectorResult();
    }
    #endregion
}
