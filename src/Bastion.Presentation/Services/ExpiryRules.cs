using Bastion.Presentation.Enums;

namespace Bastion.Presentation.Services;

/// <summary>
/// Expiry badges and the "Expiring soon" rule shared by the vault list, its banner, the
/// Home card and the reminders: expired, within 7 days, within 30 days. Days are counted
/// between local calendar dates.
/// </summary>
public static class ExpiryRules
{
    #region Constants
    public const int SoonDays = 7;
    public const int LaterDays = 30;
    #endregion

    #region Static Methods
    public static int DaysLeft(DateTimeOffset expiresAt, DateTimeOffset now)
    {
        return DateOnly.FromDateTime(expiresAt.ToLocalTime().Date).DayNumber - DateOnly.FromDateTime(now.ToLocalTime().Date).DayNumber;
    }

    public static ExpiryBadge Badge(DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        if (expiresAt == null)
            return ExpiryBadge.None;

        if (expiresAt.Value <= now)
            return ExpiryBadge.Expired;

        int days = DaysLeft(expiresAt.Value, now);

        if (days <= SoonDays)
            return ExpiryBadge.Within7Days;

        return days <= LaterDays ? ExpiryBadge.Within30Days : ExpiryBadge.None;
    }

    /// <summary>
    /// Whether the item belongs in the "Expiring soon" banner and Home card: expired, or
    /// expiring within 7 days.
    /// </summary>
    public static bool IsSoon(DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        ExpiryBadge badge = Badge(expiresAt, now);
        return badge is ExpiryBadge.Expired or ExpiryBadge.Within7Days;
    }
    #endregion
}
