using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Persistence;

namespace Bastion.Windows.Serialization;

/// <summary>
/// The formats of the files in Bastion's data folder. Version 1 is the first versioned
/// format (0.5.1). Every change from 0.1.0 to 0.5.0 only added fields, which the defaults
/// fill in, so none of these needs an upgrade step yet; a later change that renames or
/// reshapes a field adds one here with a fixture from the version before it.
/// </summary>
public static class WindowsDataFormats
{
    #region Constants
    public const int CurrentVersion = 1;
    #endregion

    #region Static Fields
    public static readonly DataFormat<AppSettings> Settings = Create(DataKind.Settings, CleaningJsonContext.Default.AppSettings);
    public static readonly DataFormat<List<string>> Exclusions = Create(DataKind.Exclusions, CleaningJsonContext.Default.ListString);
    public static readonly DataFormat<CleanRun> CleanRun = Create(DataKind.CleanHistory, CleaningJsonContext.Default.CleanRun);
    public static readonly DataFormat<CleanPlan> CleanPlan = Create(DataKind.CleanPlan, CleaningJsonContext.Default.CleanPlan);
    public static readonly DataFormat<ComponentStoreMeasurement> ComponentStore = Create(DataKind.ComponentStoreMeasurement, CleaningJsonContext.Default.ComponentStoreMeasurement);
    public static readonly DataFormat<StartupChange> StartupChange = Create(DataKind.StartupHistory, CleaningJsonContext.Default.StartupChange);
    public static readonly DataFormat<ServiceChange> ServiceChange = Create(DataKind.ServiceHistory, CleaningJsonContext.Default.ServiceChange);
    public static readonly DataFormat<AppChange> AppChange = Create(DataKind.AppHistory, CleaningJsonContext.Default.AppChange);
    public static readonly DataFormat<TweakChange> TweakChange = Create(DataKind.TweakHistory, CleaningJsonContext.Default.TweakChange);
    public static readonly DataFormat<UnlockChange> UnlockChange = Create(DataKind.UnlockHistory, CleaningJsonContext.Default.UnlockChange);
    public static readonly DataFormat<ActivityRecord> Activity = Create(DataKind.ActivityHistory, CleaningJsonContext.Default.ActivityRecord);
    public static readonly DataFormat<List<AppliedTweak>> TweakState = Create(DataKind.TweakState, CleaningJsonContext.Default.ListAppliedTweak);
    public static readonly DataFormat<List<PendingDelete>> PendingDeletes = Create(DataKind.PendingDeletes, CleaningJsonContext.Default.ListPendingDelete);
    public static readonly DataFormat<AutoScanSummary> AutoScanSummary = Create(DataKind.AutomaticScanSummary, CleaningJsonContext.Default.AutoScanSummary);
    public static readonly DataFormat<List<HealthSnapshot>> HealthSnapshots = Create(DataKind.HealthSnapshots, CleaningJsonContext.Default.ListHealthSnapshot);
    public static readonly DataFormat<ActiveSession> GameSession = Create(DataKind.GameSession, CleaningJsonContext.Default.ActiveSession);
    public static readonly DataFormat<List<NotificationRecord>> NotificationHistory = Create(DataKind.NotificationHistory, CleaningJsonContext.Default.ListNotificationRecord);
    #endregion

    #region Static Methods
    private static DataFormat<T> Create<T>(DataKind kind, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo) where T : class
    {
        return new DataFormat<T>(kind, CurrentVersion, typeInfo, []);
    }
    #endregion
}
