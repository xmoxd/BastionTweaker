using System.Text.Json;
using Bastion.EndToEnd.Areas;
using Bastion.EndToEnd.Running;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// A compact record of everything sample data mode could touch by mistake: startup
/// entries, the start type of every service, the tweak settings and whether Bastion's
/// data and install folders exist.
/// </summary>
public static class SampleFingerprint
{
    #region Constants
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    #endregion

    #region Static Methods
    public static string Take(RunPaths paths)
    {
        SortedDictionary<string, string> values = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach ((RegistryHive hive, string key) in new[] { (RegistryHive.LocalMachine, RunKey), (RegistryHive.CurrentUser, RunKey), (RegistryHive.CurrentUser, ApprovedKey), (RegistryHive.LocalMachine, ApprovedKey) })
        {
            foreach (string name in RegistryProbe.ValueNames(hive, key))
            {
                values[$"{hive}\\{key}\\{name}"] = RegistryProbe.Show(RegistryProbe.Read(hive, key, name));
            }
        }

        foreach ((RegistryHive hive, string key, string name) in TweakSteps.WatchedValues(paths))
        {
            values[$"{hive}\\{key}\\{name}"] = RegistryProbe.Show(RegistryProbe.Read(hive, key, name));
        }

        foreach (System.ServiceProcess.ServiceController service in System.ServiceProcess.ServiceController.GetServices())
        {
            using (service)
            {
                try
                {
                    values[$"service:{service.ServiceName}"] = service.StartType.ToString();
                }
                catch (InvalidOperationException)
                {
                    values[$"service:{service.ServiceName}"] = "unreadable";
                }
            }
        }

        values["folder:data"] = Directory.Exists(@"C:\ProgramData\Bastion Tweaker").ToString();
        values["folder:installed"] = Directory.Exists(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Bastion Tweaker")).ToString();
        values["folder:startup"] = string.Join('|', Directory.GetFiles(Environment.GetFolderPath(Environment.SpecialFolder.Startup)).Select(Path.GetFileName));

        // The user's own vault, subscriptions and personal history: sample data mode keeps
        // its fictional copies elsewhere and must not write here.
        string personal = PersonalFolders.Root();

        if (Directory.Exists(personal))
        {
            foreach (FileInfo file in new DirectoryInfo(personal).EnumerateFiles("*", SearchOption.AllDirectories))
            {
                values[$"personal:{Path.GetRelativePath(personal, file.FullName)}"] = $"{file.Length} {file.LastWriteTimeUtc:O}";
            }
        }

        return JsonSerializer.Serialize(values);
    }

    /// <summary>
    /// Each entry whose value differs between two fingerprints, with both values.
    /// </summary>
    public static IReadOnlyList<(string Key, string Before, string After)> Differences(string before, string after)
    {
        Dictionary<string, string> first = JsonSerializer.Deserialize<Dictionary<string, string>>(before) ?? [];
        Dictionary<string, string> second = JsonSerializer.Deserialize<Dictionary<string, string>>(after) ?? [];
        const string Missing = "(missing)";

        return first.Keys.Union(second.Keys).Order(StringComparer.Ordinal)
            .Select(key => (Key: key, Before: first.GetValueOrDefault(key, Missing), After: second.GetValueOrDefault(key, Missing)))
            .Where(difference => !string.Equals(difference.Before, difference.After, StringComparison.Ordinal))
            .ToList();
    }
    #endregion
}
