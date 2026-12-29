namespace Bastion.Core.Enums;

public enum BuiltInAppStatus
{
    /// <summary>
    /// Installed for some account or provisioned for new ones, and never removed by Bastion
    /// or restored since.
    /// </summary>
    Installed,

    /// <summary>
    /// Bastion removed it and it is still gone.
    /// </summary>
    Removed,

    /// <summary>
    /// Bastion removed it and it is back, most often after a Windows feature update.
    /// </summary>
    CameBack
}
