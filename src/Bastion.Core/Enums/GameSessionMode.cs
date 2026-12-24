namespace Bastion.Core.Enums;

/// <summary>
/// When game sessions start.
/// </summary>
public enum GameSessionMode
{
    Off,

    /// <summary>
    /// Sessions start while Bastion is open.
    /// </summary>
    On,

    /// <summary>
    /// Sessions also start when Bastion is closed, through a small background program that
    /// starts at sign-in. Needs the installed copy of Bastion.
    /// </summary>
    Automatic
}
