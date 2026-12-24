namespace Bastion.Core.Enums;

/// <summary>
/// What a later milestone may offer to do about a finding. The scan itself only reads
/// and never performs any of these actions.
/// </summary>
public enum StorageAction
{
    /// <summary>
    /// Nothing can be done from Bastion; the finding is for information only.
    /// </summary>
    None,

    /// <summary>
    /// The content can be deleted.
    /// </summary>
    Delete,

    /// <summary>
    /// The content can be moved to another drive.
    /// </summary>
    Move,

    /// <summary>
    /// The content can be made smaller in place by the tool that owns it, such as
    /// component cleanup for the component store.
    /// </summary>
    Compact,

    /// <summary>
    /// The space is controlled by a Windows setting, such as the page file size.
    /// </summary>
    SettingsChange
}
