namespace Bastion.Core.Enums;

/// <summary>
/// What was done on a personal page, as History shows it. Only the item's title or the
/// subscription's name is ever recorded with it, never a value.
/// </summary>
public enum PersonalAction
{
    Created,
    Changed,
    Deleted,
    Copied,
    Exported,
    Imported,
    Moved,
    Restored,
    BackedUp,
    PasswordChanged,
    MarkedPaid,
    Skipped,
    Cancelled
}
