using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A detector that returns findings a test wrote, or throws, to check what the scanner
/// does with whatever detectors report.
/// </summary>
public sealed class ScriptedStorageDetector : IStorageDetector
{
    #region Fields
    private readonly Func<StorageLocations, IReadOnlyList<StorageFinding>> script;
    #endregion

    #region Properties
    public StorageCategory Category { get; }
    #endregion

    public ScriptedStorageDetector(StorageCategory category, Func<StorageLocations, IReadOnlyList<StorageFinding>> script)
    {
        Category = category;
        this.script = script;
    }

    #region Public Methods
    public Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        return Task.FromResult(new StorageDetectorResult { Findings = script(locations) });
    }
    #endregion
}
