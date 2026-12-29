using System.Text.Json.Serialization;
using Bastion.Catalog.Serialization;
using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Windows.Serialization;

/// <summary>
/// Source-generated serializer metadata for the files cleaning and the app keep: camelCase property
/// names and camelCase enum values, the same shape the agent prints.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    Converters = [typeof(CamelCaseEnumConverter<StorageCategory>), typeof(CamelCaseEnumConverter<StorageSafety>), typeof(CamelCaseEnumConverter<StorageAction>), typeof(CamelCaseEnumConverter<CleanItemKind>), typeof(CamelCaseEnumConverter<CleanMode>), typeof(CamelCaseEnumConverter<CleanOutcome>), typeof(CamelCaseEnumConverter<CleanSkipReason>), typeof(CamelCaseEnumConverter<AppTheme>), typeof(CamelCaseEnumConverter<StartupLocation>), typeof(CamelCaseEnumConverter<ServiceChangeKind>), typeof(CamelCaseEnumConverter<ServiceStartType>), typeof(CamelCaseEnumConverter<AppKind>), typeof(CamelCaseEnumConverter<RegistryValueType>), typeof(CamelCaseEnumConverter<UnlockChangeKind>), typeof(CamelCaseEnumConverter<AutoScanTrigger>), typeof(CamelCaseEnumConverter<HealthTrigger>), typeof(CamelCaseEnumConverter<ActivityKind>), typeof(CamelCaseEnumConverter<GameSessionMode>), typeof(CamelCaseEnumConverter<SessionChangeKind>), typeof(CamelCaseEnumConverter<SessionEndReason>), typeof(CamelCaseEnumConverter<NotificationLevel>), typeof(CamelCaseEnumConverter<NotificationTopic>), typeof(CamelCaseEnumConverter<NotificationCommand>)])]
[JsonSerializable(typeof(CleanPlan))]
[JsonSerializable(typeof(CleanRun))]
[JsonSerializable(typeof(ComponentStoreMeasurement))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(StartupChange))]
[JsonSerializable(typeof(ServiceChange))]
[JsonSerializable(typeof(AppChange))]
[JsonSerializable(typeof(List<AppliedTweak>))]
[JsonSerializable(typeof(TweakChange))]
[JsonSerializable(typeof(List<PendingDelete>))]
[JsonSerializable(typeof(UnlockChange))]
[JsonSerializable(typeof(AutoScanSummary))]
[JsonSerializable(typeof(List<HealthSnapshot>))]
[JsonSerializable(typeof(ActivityRecord))]
[JsonSerializable(typeof(ActiveSession))]
[JsonSerializable(typeof(List<NotificationRecord>))]
internal sealed partial class CleaningJsonContext : JsonSerializerContext
{
}
