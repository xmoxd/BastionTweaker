namespace Bastion.Core.Enums;

/// <summary>
/// When a scheduled task runs. SignIn tasks are startup apps; the others are background
/// tasks.
/// </summary>
public enum TaskSchedule
{
    SignIn,
    Startup,
    Daily,
    Weekly,
    Monthly,
    Once,
    Idle,
    Event,
    Other
}
