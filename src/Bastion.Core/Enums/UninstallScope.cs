namespace Bastion.Core.Enums;

/// <summary>
/// Where an uninstall entry was found: for every user in the 64-bit or 32-bit view, or
/// for the current user only.
/// </summary>
public enum UninstallScope
{
    Machine64,
    Machine32,
    User
}
