using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Stands in for DISM's component cleanup, so no test ever starts the real one. It counts
/// its runs, remembers what had already happened when it started, and can be made to fail.
/// </summary>
public sealed class RecordingComponentStoreCleaner : IComponentStoreCleaner
{
    #region Properties
    public int RunCount { get; private set; }

    /// <summary>
    /// When set, a run fails with this message, the way a failed DISM run does.
    /// </summary>
    public string? FailureMessage { get; set; }

    /// <summary>
    /// Called as a run starts, so a test can see what was already deleted by then.
    /// </summary>
    public Action? OnRun { get; set; }
    #endregion

    #region Public Methods
    public Task CleanAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RunCount++;
        OnRun?.Invoke();

        if (FailureMessage != null)
            throw new InvalidOperationException(FailureMessage);

        return Task.CompletedTask;
    }
    #endregion
}
