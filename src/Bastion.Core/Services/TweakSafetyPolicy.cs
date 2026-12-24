using System.Text.RegularExpressions;
using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// What Bastion never offers, whatever the catalog says: nothing that turns off Windows
/// Security (including Defender and SmartScreen), Windows Update, memory integrity, User
/// Account Control or the firewall. A tweak with any operation that touches one of these
/// places is never listed, applied or undone.
///
/// Registry keys are compared case-insensitively on whole key names under either root, and
/// numbered control sets count as the current one.
/// </summary>
public static partial class TweakSafetyPolicy
{
    #region Constants
    private const string HibernationFileTypeSetting = "hibernationFileType";
    private const string CurrentControlSet = @"SYSTEM\CurrentControlSet\";
    #endregion

    #region Static Fields
    private static readonly string[] neverOfferedKeys =
    [
        @"SOFTWARE\Policies\Microsoft\Windows Defender",
        @"SOFTWARE\Microsoft\Windows Defender",
        @"SOFTWARE\Policies\Microsoft\Windows Defender Security Center",
        @"SOFTWARE\Microsoft\Windows Defender Security Center",
        @"SOFTWARE\Microsoft\Windows Security Health",
        @"SOFTWARE\Policies\Microsoft\Windows Advanced Threat Protection",
        @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate",
        @"SOFTWARE\Microsoft\WindowsUpdate",
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate",
        @"SOFTWARE\Microsoft\WindowsSelfHost",
        @"SOFTWARE\Policies\Microsoft\Windows\DeviceGuard",
        @"SYSTEM\CurrentControlSet\Control\DeviceGuard",
        @"SYSTEM\CurrentControlSet\Control\CI",
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System",
        @"SOFTWARE\Policies\Microsoft\WindowsFirewall",
        @"SYSTEM\CurrentControlSet\Services\SharedAccess",
        @"SYSTEM\CurrentControlSet\Services\WinDefend",
        @"SYSTEM\CurrentControlSet\Services\WdNisSvc",
        @"SYSTEM\CurrentControlSet\Services\WdNisDrv",
        @"SYSTEM\CurrentControlSet\Services\WdFilter",
        @"SYSTEM\CurrentControlSet\Services\WdBoot",
        @"SYSTEM\CurrentControlSet\Services\Sense",
        @"SYSTEM\CurrentControlSet\Services\SecurityHealthService",
        @"SYSTEM\CurrentControlSet\Services\wscsvc",
        @"SYSTEM\CurrentControlSet\Services\mpssvc",
        @"SYSTEM\CurrentControlSet\Services\BFE",
        @"SYSTEM\CurrentControlSet\Services\wuauserv",
        @"SYSTEM\CurrentControlSet\Services\UsoSvc",
        @"SYSTEM\CurrentControlSet\Services\WaaSMedicSvc",
        @"SYSTEM\CurrentControlSet\Services\BITS"
    ];

    private static readonly (string Key, string Value)[] neverOfferedValues =
    [
        (@"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen"),
        (@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled"),
        (@"SOFTWARE\Policies\Microsoft\Edge", "SmartScreenEnabled"),
        (@"SOFTWARE\Policies\Microsoft\Windows\Explorer", "NoAutoUpdate")
    ];

    private static readonly string[] neverOfferedTaskFolders =
    [
        @"\Microsoft\Windows\Windows Defender\",
        @"\Microsoft\Windows\WindowsUpdate\",
        @"\Microsoft\Windows\UpdateOrchestrator\",
        @"\Microsoft\Windows\WaaSMedic\",
        @"\Microsoft\Windows\InstallService\",
        @"\Microsoft\Windows\DeviceGuard\"
    ];

    private static readonly string[] neverOfferedFeaturePrefixes =
    [
        "Windows-Defender",
        "Microsoft-Windows-Subsystem-Defender",
        "HypervisorEnforcedCodeIntegrity",
        "DeviceGuard"
    ];
    #endregion

    #region Static Methods
    /// <summary>
    /// Null when Bastion may offer the tweak; otherwise why it never will.
    /// </summary>
    public static string? FindReason(TweakDefinition tweak)
    {
        if (tweak.Operations.Count == 0)
            return "It makes no change.";

        foreach (TweakOperation operation in tweak.Operations)
        {
            string? reason = FindReason(operation);

            if (reason != null)
                return reason;
        }

        return null;
    }

    public static bool IsOffered(TweakDefinition tweak)
    {
        return FindReason(tweak) == null;
    }

    private static string? FindReason(TweakOperation operation)
    {
        return operation.Kind switch
        {
            TweakOperationKind.RegistryValue => FindRegistryReason(operation),
            TweakOperationKind.PowerSetting => string.Equals(operation.Target, HibernationFileTypeSetting, StringComparison.Ordinal) ? null : $"The power setting '{operation.Target}' is not one Bastion changes.",
            TweakOperationKind.ScheduledTask => neverOfferedTaskFolders.Any(folder => (operation.Target.TrimEnd('\\') + "\\").StartsWith(folder, StringComparison.OrdinalIgnoreCase)) ? $"The task '{operation.Target}' belongs to Windows Security or Windows Update." : null,
            TweakOperationKind.OptionalFeature => neverOfferedFeaturePrefixes.Any(prefix => operation.Target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ? $"The feature '{operation.Target}' belongs to Windows Security." : null,
            _ => "It uses an unknown kind of change."
        };
    }

    private static string? FindRegistryReason(TweakOperation operation)
    {
        if (string.IsNullOrWhiteSpace(operation.ValueName) || operation.ValueType == RegistryValueType.Other)
            return "It names no registry value.";

        if (operation.Target.Contains("..", StringComparison.Ordinal) || operation.Target.StartsWith('\\'))
            return "Its registry key is not a plain key path.";

        string key = Normalize(operation.Target);

        foreach (string neverOffered in neverOfferedKeys)
        {
            if (IsSameOrUnder(key, Normalize(neverOffered)))
                return $"The key '{operation.Target}' belongs to Windows Security, Windows Update, memory integrity, User Account Control or the firewall.";
        }

        foreach ((string neverKey, string neverValue) in neverOfferedValues)
        {
            if (string.Equals(key, Normalize(neverKey), StringComparison.OrdinalIgnoreCase) && string.Equals(operation.ValueName, neverValue, StringComparison.OrdinalIgnoreCase))
                return $"The value '{operation.ValueName}' turns off part of Windows Security or Windows Update.";
        }

        return null;
    }

    private static bool IsSameOrUnder(string key, string parent)
    {
        return string.Equals(key, parent, StringComparison.OrdinalIgnoreCase) || key.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Trims separators, folds repeated ones, and reads ControlSet001 and the like as
    /// CurrentControlSet.
    /// </summary>
    private static string Normalize(string key)
    {
        string trimmed = RepeatedSeparators().Replace(key.Trim().Trim('\\'), "\\");
        return NumberedControlSet().Replace(trimmed, CurrentControlSet);
    }

    [GeneratedRegex(@"\\{2,}")]
    private static partial Regex RepeatedSeparators();

    [GeneratedRegex(@"^SYSTEM\\ControlSet\d{3}\\", RegexOptions.IgnoreCase)]
    private static partial Regex NumberedControlSet();
    #endregion
}
