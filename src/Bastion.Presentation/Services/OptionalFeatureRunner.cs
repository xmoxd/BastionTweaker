using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Presentation.Models;

namespace Bastion.Presentation.Services;

/// <summary>
/// Starts the parts of Bastion it can do without, each on its own. A part that throws is
/// written to problems.txt with scrubbed details and listed in <see cref="Failures"/>, which
/// the shell shows; the app carries on without it.
///
/// Flow: start a part -> it throws -> scrub -> problems.txt -> Failures -> Changed
/// </summary>
public sealed class OptionalFeatureRunner
{
    #region Fields
    private readonly ICrashReports reports;
    private readonly Lock gate = new Lock();
    private readonly List<OptionalFeatureFailure> failures = [];
    #endregion

    #region Properties
    public IReadOnlyList<OptionalFeatureFailure> Failures
    {
        get
        {
            lock (gate)
            {
                return failures.ToList();
            }
        }
    }
    #endregion

    #region Events
    /// <summary>
    /// Raised on the thread where the part failed.
    /// </summary>
    public event EventHandler? Changed;
    #endregion

    public OptionalFeatureRunner(ICrashReports reports)
    {
        this.reports = reports;
    }

    #region Public Methods
    /// <summary>
    /// Runs the part's start on this thread. False when it failed.
    /// </summary>
    public bool Run(OptionalFeature feature, Action start)
    {
        try
        {
            start();
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Report(feature, exception);
            return false;
        }
    }

    /// <summary>
    /// Runs the part's start off the UI thread. False when it failed.
    /// </summary>
    public async Task<bool> RunAsync(OptionalFeature feature, Func<Task> start, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Run(start, cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Report(feature, exception);
            return false;
        }
    }

    /// <summary>
    /// Records a part that failed after it started, such as on a timer.
    /// </summary>
    public void Report(OptionalFeature feature, Exception exception)
    {
        string details = CrashTextScrubber.Scrub($"{feature}: 0x{exception.HResult:X8} {exception}");
        reports.RecordProblem(details);

        lock (gate)
        {
            if (failures.Any(failure => failure.Feature == feature))
                return;

            failures.Add(new OptionalFeatureFailure(feature, details));
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
    #endregion
}
