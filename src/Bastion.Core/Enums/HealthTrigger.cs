namespace Bastion.Core.Enums;

/// <summary>
/// What made Bastion take a health snapshot.
/// </summary>
public enum HealthTrigger
{
    FirstRun,

    Clean,

    Tweak,

    Startup,

    Service,

    /// <summary>
    /// Windows started again since the last snapshot, so there is a new start-up time.
    /// </summary>
    Restart
}
