using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.App.Services;

/// <summary>
/// The app asks for administrator rights when it starts and does all its work in-process,
/// so it never hands a change to an elevated agent. When it was started without those
/// rights anyway, a change that needs them is reported as unavailable instead.
/// </summary>
public sealed class NotElevatedAgentRunner : IElevatedAgentRunner
{
    #region Public Methods
    public Task<ElevatedRunResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        return Task.FromResult(ElevatedRunResult.Unavailable);
    }
    #endregion
}
