namespace Bastion.Core.Enums;

/// <summary>
/// One kind of data Bastion keeps in a file, named to the user when that file cannot be
/// read and is reset.
/// </summary>
public enum DataKind
{
    Settings,
    Exclusions,
    CleanHistory,
    CleanPlan,
    ComponentStoreMeasurement,
    StartupHistory,
    ServiceHistory,
    AppHistory,
    TweakHistory,
    UnlockHistory,
    ActivityHistory,
    TweakState,
    PendingDeletes,
    AutomaticScanSummary,
    HealthSnapshots,
    GameSession,
    Subscriptions,
    Reminders,
    ShownReminders,
    PersonalHistory,
    VaultState,
    VaultSettings,
    NotificationHistory
}
