namespace Bastion.EndToEnd.Enums;

/// <summary>
/// The kinds of startup entry the Startup steps create, one of each.
/// </summary>
public enum StartupEntryKind
{
    UserRun,
    MachineRun,
    MachineRun32,
    UserFolder,
    AllUsersFolder,
    SignInTask,
    BackgroundTask
}
