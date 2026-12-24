using Bastion.Core.Models;

namespace Bastion.Presentation.Messages;

/// <summary>
/// Sent when a clean has been applied, so pages showing drive space or the last clean
/// can refresh without a restart.
/// </summary>
public sealed class CleanFinishedMessage
{
    #region Properties
    public CleanRun Run { get; }
    #endregion

    public CleanFinishedMessage(CleanRun run)
    {
        Run = run;
    }
}
