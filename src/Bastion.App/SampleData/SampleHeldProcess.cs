using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.App.SampleData;

/// <summary>
/// A program of the fictional PC holding the sample file. Closing or ending it only
/// marks it gone; no real process is touched.
/// </summary>
public sealed class SampleHeldProcess : IHeldProcess
{
    #region Properties
    public int ProcessId { get; init; }

    public required string Name { get; init; }

    public string? ImagePath { get; init; }

    public DateTimeOffset StartTime { get; init; }

    public HolderKind Kind { get; init; }

    public string? ServiceName { get; init; }

    public bool CanAct { get; init; } = true;

    public bool IsCritical { get; init; }

    public bool HasExited { get; private set; }
    #endregion

    #region Public Methods
    public bool IsSameProcess()
    {
        return !HasExited;
    }

    public bool RequestClose()
    {
        HasExited = true;
        return true;
    }

    public Task<bool> WaitForExitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        return Task.FromResult(HasExited);
    }

    public void Terminate()
    {
        HasExited = true;
    }

    public void Dispose()
    {
    }
    #endregion
}
