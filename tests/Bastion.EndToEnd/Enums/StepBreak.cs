namespace Bastion.EndToEnd.Enums;

/// <summary>
/// What has to happen to the machine after a step before the next one can check the
/// outcome. The runner saves its place, asks for it and stops; it starts again when the
/// user is signed in again.
/// </summary>
public enum StepBreak
{
    None,

    SignOut,

    Restart
}
