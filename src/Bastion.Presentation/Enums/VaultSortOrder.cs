namespace Bastion.Presentation.Enums;

/// <summary>
/// How the items at each level of the vault list are ordered. Folders always come first,
/// by name.
/// </summary>
public enum VaultSortOrder
{
    Name,
    LastChanged,
    Type
}
