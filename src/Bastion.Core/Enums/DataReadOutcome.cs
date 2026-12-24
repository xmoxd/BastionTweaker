namespace Bastion.Core.Enums;

public enum DataReadOutcome
{
    /// <summary>
    /// The file was in the current format.
    /// </summary>
    Loaded,

    /// <summary>
    /// The file was written by an earlier version and was brought up to date in memory.
    /// </summary>
    Upgraded,

    /// <summary>
    /// The file is damaged or not in any format Bastion knows.
    /// </summary>
    Unreadable,

    /// <summary>
    /// The file was written by a newer version of Bastion.
    /// </summary>
    NewerVersion
}
