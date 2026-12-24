namespace Bastion.Presentation.Enums;

/// <summary>
/// How a line on Home's "Due soon" and "Expiring soon" cards shows its date: plain, amber
/// for a free trial ending or an item expiring within a week, red once something has expired.
/// </summary>
public enum ReminderTone
{
    Plain,
    Caution,
    Critical
}
