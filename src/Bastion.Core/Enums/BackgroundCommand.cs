namespace Bastion.Core.Enums;

/// <summary>
/// The only things Bastion.Background does. Each is one fixed word on its command line.
/// </summary>
public enum BackgroundCommand
{
    SignIn,
    Weekly,
    Notify,

    /// <summary>
    /// Runs game sessions while Automatic mode is on; started by its own sign-in task.
    /// </summary>
    GameWatch
}
