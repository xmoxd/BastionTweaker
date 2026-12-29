namespace Bastion.Presentation.Enums;

/// <summary>
/// The keyboard shortcuts the vault list's menus show. Pressing one in the list runs the
/// menu command that shows it, for the row that has the focus.
/// </summary>
public enum VaultMenuShortcut
{
    None,
    NewFolder,
    Rename,
    Delete,
    CopySecret,
    Edit
}
