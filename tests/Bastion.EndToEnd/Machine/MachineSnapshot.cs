using System.ServiceProcess;
using System.Text.Json;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// The parts of the machine the tests touch, written before and after a run: Windows'
/// build, startup entries, scheduled tasks outside Windows' own folder, services, the
/// tweak settings, installed apps, Bastion's own folders and the test folder.
/// </summary>
public static class MachineSnapshot
{
    #region Constants
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string VersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    #endregion

    #region Static Fields
    private static readonly JsonSerializerOptions options = new JsonSerializerOptions { WriteIndented = true };
    #endregion

    #region Static Methods
    /// <summary>
    /// Windows' edition, version and build, for the report.
    /// </summary>
    public static string DescribeWindows()
    {
        string product = RegistryProbe.Show(RegistryProbe.Read(RegistryHive.LocalMachine, VersionKey, "ProductName"));
        string display = RegistryProbe.Show(RegistryProbe.Read(RegistryHive.LocalMachine, VersionKey, "DisplayVersion"));
        string build = RegistryProbe.Show(RegistryProbe.Read(RegistryHive.LocalMachine, VersionKey, "CurrentBuild"));
        string revision = RegistryProbe.Show(RegistryProbe.Read(RegistryHive.LocalMachine, VersionKey, "UBR"));
        int number = int.TryParse(build, out int parsed) ? parsed : 0;

        // Windows 11 still reports "Windows 10" in ProductName.
        if (number >= 22000)
            product = product.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);

        return $"{product} {display}, build {build}.{revision}, virtual machine";
    }

    public static void Write(string path, string workFolder, IEnumerable<(RegistryHive Hive, string Key, string Value)> tweakValues)
    {
        Dictionary<string, object> snapshot = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["windows"] = DescribeWindows(),
            ["takenUtc"] = DateTime.UtcNow,
            ["runAllUsers"] = Values(RegistryHive.LocalMachine, RunKey, RegistryView.Registry64),
            ["runAllUsers32"] = Values(RegistryHive.LocalMachine, RunKey, RegistryView.Registry32),
            ["runThisUser"] = Values(RegistryHive.CurrentUser, RunKey, RegistryView.Registry64),
            ["startupFolderThisUser"] = Files(Environment.GetFolderPath(Environment.SpecialFolder.Startup)),
            ["startupFolderAllUsers"] = Files(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)),
            ["tasks"] = Tasks(),
            ["services"] = Services(),
            ["tweakSettings"] = tweakValues.ToDictionary(item => $"{item.Hive}\\{item.Key}\\{item.Value}", item => RegistryProbe.Show(RegistryProbe.Read(item.Hive, item.Key, item.Value)), StringComparer.OrdinalIgnoreCase),
            ["installedAllUsers"] = RegistryProbe.SubKeyNames(RegistryHive.LocalMachine, UninstallKey),
            ["installedThisUser"] = RegistryProbe.SubKeyNames(RegistryHive.CurrentUser, UninstallKey),
            ["bastionData"] = Directory.Exists(@"C:\ProgramData\Bastion Tweaker"),
            ["bastionInstalled"] = Directory.Exists(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Bastion Tweaker")),
            ["workFolder"] = Directory.Exists(workFolder) ? Directory.GetFileSystemEntries(workFolder, "*", SearchOption.AllDirectories).Length : 0,
        };

        File.WriteAllText(path, Reporting.Redaction.Apply(JsonSerializer.Serialize(snapshot, options)));
    }
    #endregion

    #region Private Methods
    private static Dictionary<string, string> Values(RegistryHive hive, string key, RegistryView view)
    {
        return RegistryProbe.ValueNames(hive, key, view).ToDictionary(name => name, name => RegistryProbe.Show(RegistryProbe.Read(hive, key, name, view)), StringComparer.OrdinalIgnoreCase);
    }

    private static List<string> Files(string folder)
    {
        return Directory.Exists(folder) ? Directory.GetFiles(folder).Select(Path.GetFileName).OfType<string>().ToList() : [];
    }

    private static List<string> Tasks()
    {
        ShellResult result = Shell.Run("schtasks.exe", "/Query", "/FO", "CSV", "/NH");
        return result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(line => !line.StartsWith("\"\\Microsoft\\", StringComparison.OrdinalIgnoreCase) && !line.StartsWith("\"TaskName", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToList();
    }

    private static Dictionary<string, string> Services()
    {
        Dictionary<string, string> services = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (ServiceController service in ServiceController.GetServices())
        {
            using (service)
            {
                try
                {
                    services[service.ServiceName] = $"{service.StartType} {service.Status}";
                }
                catch (InvalidOperationException)
                {
                    services[service.ServiceName] = "unreadable";
                }
            }
        }

        return services;
    }
    #endregion
}
