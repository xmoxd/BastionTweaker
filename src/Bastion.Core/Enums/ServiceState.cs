namespace Bastion.Core.Enums;

public enum ServiceState
{
    Stopped,

    Running,

    /// <summary>
    /// Starting, stopping or paused.
    /// </summary>
    Changing
}
