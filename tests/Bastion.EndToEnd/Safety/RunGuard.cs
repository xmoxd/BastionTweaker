using System.Text.Json;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Safety;

/// <summary>
/// The end-to-end tests change Windows on purpose: they install services, write startup
/// entries, apply every tweak and delete files. They run only when both are true:
///
/// - the setup step (tools/e2e/Initialize-E2EGuest.ps1) left its marker on this machine,
///   naming this machine's own id, so a marker copied from elsewhere does not count;
/// - the firmware says this is a virtual machine.
///
/// Every command of this exe passes here first, the fixture programs included.
/// </summary>
public static class RunGuard
{
    #region Constants
    public const string MarkerPath = @"C:\ProgramData\BastionE2E\marker.json";
    public const string Purpose = "bastion-end-to-end";
    private const string CryptographyKey = @"SOFTWARE\Microsoft\Cryptography";
    private const string MachineGuidValue = "MachineGuid";
    #endregion

    #region Static Methods
    /// <summary>
    /// Null when the tests may run here; otherwise why not, in plain words.
    /// </summary>
    public static string? FindReasonToRefuse()
    {
        if (!File.Exists(MarkerPath))
            return $"There is no end-to-end marker at {MarkerPath}. Only tools/e2e/Initialize-E2EGuest.ps1 creates it, inside a disposable test machine.";

        string? markedMachine;

        try
        {
            using JsonDocument marker = JsonDocument.Parse(File.ReadAllText(MarkerPath));
            JsonElement root = marker.RootElement;

            if (!root.TryGetProperty("purpose", out JsonElement purpose) || !string.Equals(purpose.GetString(), Purpose, StringComparison.Ordinal))
                return $"The marker at {MarkerPath} is not an end-to-end marker.";

            markedMachine = root.TryGetProperty("machineGuid", out JsonElement guid) ? guid.GetString() : null;
        }
        catch (JsonException)
        {
            return $"The marker at {MarkerPath} cannot be read.";
        }

        string? thisMachine = ReadMachineGuid();

        if (thisMachine == null || !string.Equals(markedMachine, thisMachine, StringComparison.OrdinalIgnoreCase))
            return "The end-to-end marker was made for another machine.";

        if (VirtualMachineCheck.FindVirtualPlatform() == null)
            return "This is not a virtual machine. The end-to-end tests change Windows and run only on a disposable virtual machine.";

        return null;
    }

    public static string? ReadMachineGuid()
    {
        using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using RegistryKey? cryptography = machine.OpenSubKey(CryptographyKey);
        return cryptography?.GetValue(MachineGuidValue) as string;
    }
    #endregion
}
