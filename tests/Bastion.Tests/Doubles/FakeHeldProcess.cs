using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A holder whose answers the test sets, recording what was done to it.
/// </summary>
public sealed class FakeHeldProcess : IHeldProcess
{
    #region Properties
    public int ProcessId { get; init; } = 7731;

    public string Name { get; init; } = "Fabrikam Video Editor";

    public string? ImagePath { get; init; } = @"C:\Program Files\Fabrikam\Video Editor\fvedit.exe";

    public DateTimeOffset StartTime { get; init; } = new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);

    public HolderKind Kind { get; init; } = HolderKind.App;

    public string? ServiceName { get; init; }

    public bool CanAct { get; init; } = true;

    public bool IsCritical { get; set; }

    public bool StillSame { get; set; } = true;

    public bool ExitsWhenAsked { get; set; } = true;

    public List<string> Actions { get; } = [];

    public bool IsDisposed { get; private set; }
    #endregion

    #region Public Methods
    public bool IsSameProcess()
    {
        return StillSame;
    }

    public bool RequestClose()
    {
        Actions.Add("close");
        return true;
    }

    public Task<bool> WaitForExitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        return Task.FromResult(ExitsWhenAsked || Actions.Contains("terminate"));
    }

    public void Terminate()
    {
        Actions.Add("terminate");
    }

    public void Dispose()
    {
        IsDisposed = true;
    }
    #endregion
}
