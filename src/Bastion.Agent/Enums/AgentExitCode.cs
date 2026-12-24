namespace Bastion.Agent.Enums;

/// <summary>
/// Process exit codes returned by the agent. The app reads these to decide what to
/// tell the user, so existing values never change meaning.
/// </summary>
public enum AgentExitCode
{
    /// <summary>
    /// The command finished, or usage was printed on request.
    /// </summary>
    Success = 0,

    /// <summary>
    /// The command started but failed.
    /// </summary>
    CommandFailed = 1,

    /// <summary>
    /// The command line named no known command.
    /// </summary>
    UsageError = 2,

    /// <summary>
    /// The command needs administrator rights and elevation was declined or did not
    /// take effect.
    /// </summary>
    NotElevated = 3,

    /// <summary>
    /// A clean was asked to apply a plan that is missing or older than ten minutes, so
    /// nothing was deleted.
    /// </summary>
    PlanRejected = 4
}
