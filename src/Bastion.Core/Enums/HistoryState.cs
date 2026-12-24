namespace Bastion.Core.Enums;

/// <summary>
/// Whether a change in History can be undone: cleans and uninstalls never can; a change
/// already undone, or changed again since, is not offered.
/// </summary>
public enum HistoryState
{
    CanUndo,
    CantBeUndone,
    Undone,
    ChangedLater,

    /// <summary>
    /// Moved to the Recycle Bin, where the user can restore it; Bastion offers no undo.
    /// </summary>
    InRecycleBin,

    /// <summary>
    /// A vault or subscription action, shown for the record only.
    /// </summary>
    Recorded,

    /// <summary>
    /// Everything the action changed for a while has been put back, such as after a game
    /// session.
    /// </summary>
    Restored
}
