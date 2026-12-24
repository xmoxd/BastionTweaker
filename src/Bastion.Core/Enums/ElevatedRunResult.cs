namespace Bastion.Core.Enums;

public enum ElevatedRunResult
{
    Succeeded,

    /// <summary>
    /// The user declined the administrator prompt.
    /// </summary>
    Declined,

    /// <summary>
    /// This host cannot run anything elevated; the app expects to be elevated already.
    /// </summary>
    Unavailable,

    Failed
}
