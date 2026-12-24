namespace Bastion.Core.Enums;

/// <summary>
/// How saving the automatic scan choices went.
/// </summary>
public enum AutoScanSaveResult
{
    Saved,

    /// <summary>
    /// A scan was turned on while Bastion runs from somewhere other than its installed
    /// folder. No task was created, because a task that starts a program from a folder a
    /// normal process can change would let any program gain administrator rights.
    /// </summary>
    NeedsInstall,

    /// <summary>
    /// The installed agent does not match the files this build was made with.
    /// </summary>
    AgentNotVerified,

    Failed
}
