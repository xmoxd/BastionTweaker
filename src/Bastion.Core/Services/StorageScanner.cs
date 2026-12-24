using System.Diagnostics;
using System.Globalization;
using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Runs every storage detector over the same locations and turns their results into
/// one report. The scan only reads.
///
/// Flow: resolve locations, run the detectors side by side, pass every finding through
/// the protected-folder policy, drop duplicates and findings inside excluded paths, then
/// total per category. A detector
/// that throws becomes an issue in the report instead of failing the scan. The component
/// store's detector runs only when the request asks to measure it.
///
/// Progress names the detectors still running and passes on how far each has come.
/// Cancelling ends the scan at once, even when a detector is slow to notice.
/// </summary>
public sealed class StorageScanner
{
    #region Static Fields
    private static readonly CompositeFormat detectorFailedFormat = CompositeFormat.Parse("The detector stopped before finishing: {0}");
    #endregion

    #region Fields
    private readonly List<IStorageDetector> detectors;
    private readonly IStorageLocationsProvider locationsProvider;
    private readonly IElevationService elevationService;
    #endregion

    public StorageScanner(IEnumerable<IStorageDetector> detectors, IStorageLocationsProvider locationsProvider, IElevationService elevationService)
    {
        this.detectors = detectors.OrderBy(detector => detector.Category).ToList();
        this.locationsProvider = locationsProvider;
        this.elevationService = elevationService;
    }

    #region Public Methods
    /// <summary>
    /// Scans the machine and returns the report. Progress is reported once per detector as
    /// it finishes, and whenever a detector reports a step. Cancelling stops the detectors
    /// and throws straight away; a detector that has not stopped yet is left to finish on
    /// its own and its result is dropped.
    /// </summary>
    public async Task<StorageScanReport> ScanAsync(StorageScanRequest request, IProgress<StorageScanProgress>? progress, CancellationToken cancellationToken)
    {
        DateTimeOffset startedAt = DateTimeOffset.Now;
        Stopwatch stopwatch = Stopwatch.StartNew();
        StorageLocations locations = locationsProvider.GetLocations(request);
        ProtectedStoragePolicy policy = new ProtectedStoragePolicy(locations);
        ExclusionList exclusions = new ExclusionList(request.Exclusions);
        List<IStorageDetector> active = detectors.Where(detector => request.MeasureComponentStore || detector.Category != StorageCategory.ComponentStore).ToList();
        ProgressCounter counter = new ProgressCounter(active.Select(detector => detector.Category).ToList(), progress, policy, exclusions);

        List<Task<DetectorOutcome>> runs = active.Select(detector => RunDetectorAsync(detector, locations, counter, cancellationToken)).ToList();
        DetectorOutcome[] outcomes = await Task.WhenAll(runs).WaitAsync(cancellationToken);

        List<StorageFinding> findings = CollectFindings(outcomes, policy, exclusions);
        List<StorageScanIssue> issues = outcomes.SelectMany(outcome => outcome.Issues).ToList();

        return new StorageScanReport
        {
            StartedAt = startedAt,
            Elapsed = stopwatch.Elapsed,
            IsElevated = elevationService.IsProcessElevated(),
            Totals = BuildTotals(active, findings),
            Findings = findings,
            Issues = issues
        };
    }
    #endregion

    #region Private Methods
    private static async Task<DetectorOutcome> RunDetectorAsync(IStorageDetector detector, StorageLocations locations, ProgressCounter counter, CancellationToken cancellationToken)
    {
        DetectorOutcome outcome;

        try
        {
            IProgress<StorageStepProgress> steps = new StepReporter(counter, detector.Category);
            StorageDetectorResult result = await Task.Run(() => detector.DetectAsync(locations, steps, cancellationToken), cancellationToken);
            List<StorageScanIssue> issues = result.Issues.Select(message => new StorageScanIssue { Category = detector.Category, Message = message }).ToList();
            List<StorageFinding> findings = result.Findings.Where(finding => finding.Category == detector.Category).ToList();
            outcome = new DetectorOutcome(detector.Category, findings, issues);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            StorageScanIssue issue = new StorageScanIssue { Category = detector.Category, Message = string.Format(CultureInfo.InvariantCulture, detectorFailedFormat, exception.Message) };
            outcome = new DetectorOutcome(detector.Category, [], [issue]);
        }

        counter.Complete(detector.Category, outcome.Findings);
        return outcome;
    }

    private static List<StorageFinding> CollectFindings(IEnumerable<DetectorOutcome> outcomes, ProtectedStoragePolicy policy, ExclusionList exclusions)
    {
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<StorageFinding> findings = [];

        foreach (StorageFinding finding in outcomes.SelectMany(outcome => outcome.Findings))
        {
            if (exclusions.IsExcluded(finding.Path))
                continue;

            StorageFinding enforced = policy.Enforce(finding);
            string identity = $"{enforced.Category}|{StoragePath.Normalize(enforced.Path)}";

            if (seen.Add(identity))
                findings.Add(enforced);
        }

        return findings
            .OrderBy(finding => finding.Category)
            .ThenByDescending(finding => finding.SizeOnDisk)
            .ThenBy(finding => finding.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<StorageCategoryTotal> BuildTotals(List<IStorageDetector> active, List<StorageFinding> findings)
    {
        return active
            .Select(detector => detector.Category)
            .Distinct()
            .Select(category => BuildTotal(category, findings.Where(finding => finding.Category == category).ToList()))
            .ToList();
    }

    private static StorageCategoryTotal BuildTotal(StorageCategory category, List<StorageFinding> findings)
    {
        return new StorageCategoryTotal
        {
            Category = category,
            FindingCount = findings.Count,
            SizeOnDisk = findings.Sum(finding => finding.SizeOnDisk),
            LogicalSize = findings.Sum(finding => finding.LogicalSize),
            SafeSizeOnDisk = findings.Where(finding => finding.Safety == StorageSafety.Safe).Sum(finding => finding.SizeOnDisk),
            ReviewSizeOnDisk = findings.Where(finding => finding.Safety == StorageSafety.Review).Sum(finding => finding.SizeOnDisk),
            ProtectedSizeOnDisk = findings.Where(finding => finding.Safety == StorageSafety.Protected).Sum(finding => finding.SizeOnDisk)
        };
    }
    #endregion

    private sealed record DetectorOutcome(StorageCategory Category, List<StorageFinding> Findings, List<StorageScanIssue> Issues);

    /// <summary>
    /// Counts finished detectors and reports each one with the safe and review space it
    /// found, judged by the same exclusions and protected-folder policy as the report, and
    /// passes on each detector's steps. Every report names the detectors still running.
    /// </summary>
    private sealed class ProgressCounter
    {
        #region Fields
        private readonly List<StorageCategory> categories;
        private readonly HashSet<StorageCategory> finished = [];
        private readonly IProgress<StorageScanProgress>? progress;
        private readonly ProtectedStoragePolicy policy;
        private readonly ExclusionList exclusions;
        #endregion

        public ProgressCounter(List<StorageCategory> categories, IProgress<StorageScanProgress>? progress, ProtectedStoragePolicy policy, ExclusionList exclusions)
        {
            this.categories = categories;
            this.progress = progress;
            this.policy = policy;
            this.exclusions = exclusions;
        }

        #region Public Methods
        public void Complete(StorageCategory category, IReadOnlyList<StorageFinding> findings)
        {
            List<StorageFinding> counted = progress == null ? [] : findings.Where(finding => !exclusions.IsExcluded(finding.Path)).Select(policy.Enforce).ToList();

            lock (finished)
            {
                finished.Add(category);

                progress?.Report(new StorageScanProgress
                {
                    Category = category,
                    RunningCategories = Running(),
                    CompletedCount = finished.Count,
                    TotalCount = categories.Count,
                    SafeSizeOnDisk = counted.Where(finding => finding.Safety == StorageSafety.Safe).Sum(finding => finding.SizeOnDisk),
                    ReviewSizeOnDisk = counted.Where(finding => finding.Safety == StorageSafety.Review).Sum(finding => finding.SizeOnDisk)
                });
            }
        }

        public void Step(StorageCategory category, StorageStepProgress step)
        {
            if (progress == null)
                return;

            lock (finished)
            {
                // A step that arrives after its detector finished would undo the finish.
                if (finished.Contains(category))
                    return;

                progress.Report(new StorageScanProgress { Category = category, Step = step, RunningCategories = Running(), CompletedCount = finished.Count, TotalCount = categories.Count });
            }
        }
        #endregion

        #region Private Methods
        private List<StorageCategory> Running()
        {
            return categories.Where(category => !finished.Contains(category)).ToList();
        }
        #endregion
    }

    /// <summary>
    /// Hands one detector's steps to the counter under the detector's category.
    /// </summary>
    private sealed class StepReporter : IProgress<StorageStepProgress>
    {
        #region Fields
        private readonly ProgressCounter counter;
        private readonly StorageCategory category;
        #endregion

        public StepReporter(ProgressCounter counter, StorageCategory category)
        {
            this.counter = counter;
            this.category = category;
        }

        #region Public Methods
        public void Report(StorageStepProgress value)
        {
            counter.Step(category, value);
        }
        #endregion
    }
}
