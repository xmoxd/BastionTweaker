namespace Bastion.Core.Models;

/// <summary>
/// How far one detector has come through its own work, such as the build folders it
/// measures. A total of zero means the detector does not know yet how much there is.
/// </summary>
public sealed class StorageStepProgress
{
    #region Properties
    public int CompletedCount { get; init; }

    public int TotalCount { get; init; }
    #endregion
}
