using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Stands in for Windows' Disk Cleanup handlers, so no test ever starts cleanmgr. It
/// remembers each handler it was asked to run.
/// </summary>
public sealed class RecordingWindowsCleanupRunner : IWindowsCleanupRunner
{
    #region Properties
    public List<string> Handlers { get; } = [];
    #endregion

    #region Public Methods
    public Task RunAsync(string handlerName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Handlers.Add(handlerName);
        return Task.CompletedTask;
    }
    #endregion
}
