using System.Management;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.System.Threading;

namespace Bastion.Windows.Unlock;

/// <summary>
/// The helper side of looking for holders, run as "Bastion.Agent --find-holders path
/// [--folder]" by <see cref="WindowsHolderFinder"/>. It does the work that can block, so the
/// app only waits on another process and can end it when it takes too long.
///
/// Flow: quick check (nothing has it open → "free") → Restart Manager → open handles, each
/// holder written as soon as it is found → "done", or "incomplete" when the handle scan
/// stopped early. A "progress" line is written regularly, so the app can tell a slow search
/// from a stuck one. Every line is one JSON object; nothing else is written to the output.
/// </summary>
public static class HolderLookup
{
    #region Constants
    public const string Switch = "--find-holders";
    public const string FolderSwitch = "--folder";
    internal const string KindFree = "free";
    internal const string KindHolder = "holder";
    internal const string KindProgress = "progress";
    internal const string KindDone = "done";
    internal const string KindIncomplete = "incomplete";
    private const int MostFolderFiles = 1000;
    #endregion

    #region Static Fields
    /// <summary>
    /// How long the handle scan may take inside the helper.
    /// </summary>
    internal static readonly TimeSpan HandleScanLimit = TimeSpan.FromSeconds(6);
    #endregion

    #region Static Methods
    /// <summary>
    /// Runs the lookup for the arguments after <see cref="Switch"/> and writes its lines to
    /// the output. Returns the process exit code.
    /// </summary>
    public static int Run(IReadOnlyList<string> arguments, Stream output)
    {
        if (arguments.Count is < 1 or > 2 || (arguments.Count == 2 && !string.Equals(arguments[1], FolderSwitch, StringComparison.Ordinal)))
            return 2;

        string path = arguments[0];
        bool isFolder = arguments.Count == 2;
        using StreamWriter writer = new StreamWriter(output, new UTF8Encoding(false)) { AutoFlush = true };
        WriteKind(writer, KindProgress);

        if (FreeCheck.IsFree(path, isFolder))
        {
            WriteKind(writer, KindFree);
            WriteKind(writer, KindDone);
            return 0;
        }

        HashSet<int> found = [];

        foreach (RestartManagerHolder holder in RestartManagerHolders.Find(isFolder ? ListFiles(path) : [path]))
        {
            WriteHolder(writer, holder.ProcessId, holder.StartTime, holder.Name, holder.ServiceName, holder.IsCritical);
            found.Add(holder.ProcessId);
        }

        WriteKind(writer, KindProgress);
        HandleScanResult scan = OpenHandleScanner.Find(path, isFolder, HandleScanLimit, () => WriteKind(writer, KindProgress), CancellationToken.None);

        foreach (int processId in scan.Holders.Where(processId => !found.Contains(processId)))
        {
            long startTime = ReadStartTime(processId);
            List<(string Name, string DisplayName)> services = ServicesIn(processId);

            if (services.Count == 0)
                WriteHolder(writer, processId, startTime, null, null, false);

            foreach ((string name, string displayName) in services)
                WriteHolder(writer, processId, startTime, displayName, name, false);
        }

        WriteKind(writer, scan.IsComplete ? KindDone : KindIncomplete);
        return 0;
    }

    private static void WriteKind(StreamWriter writer, string kind)
    {
        writer.WriteLine("{\"kind\":\"" + kind + "\"}");
    }

    private static void WriteHolder(StreamWriter writer, int processId, long startTime, string? name, string? serviceName, bool isCritical)
    {
        using MemoryStream buffer = new MemoryStream();

        using (Utf8JsonWriter json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("kind", KindHolder);
            json.WriteNumber("pid", processId);
            json.WriteNumber("start", startTime);
            json.WriteString("name", name);
            json.WriteString("service", serviceName);
            json.WriteBoolean("critical", isCritical);
            json.WriteEndObject();
        }

        writer.WriteLine(Encoding.UTF8.GetString(buffer.ToArray()));
    }

    /// <summary>
    /// Files inside the folder, without following links, for the Restart Manager.
    /// </summary>
    private static List<string> ListFiles(string folder)
    {
        System.IO.EnumerationOptions options = new System.IO.EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };

        try
        {
            return Directory.EnumerateFiles(folder, "*", options).Take(MostFolderFiles).ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static long ReadStartTime(int processId)
    {
        using SafeFileHandle process = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        return process.IsInvalid ? 0 : WindowsHeldProcess.ReadStartTime(process);
    }

    private static List<(string Name, string DisplayName)> ServicesIn(int processId)
    {
        List<(string, string)> services = [];

        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher($"SELECT Name, DisplayName FROM Win32_Service WHERE ProcessId = {processId}");

            foreach (ManagementBaseObject service in searcher.Get())
            {
                using (service)
                {
                    if (service["Name"] is string name)
                        services.Add((name, service["DisplayName"] as string ?? name));
                }
            }
        }
        catch (ManagementException)
        {
            // Without the service list the process is shown as a process.
        }

        return services;
    }
    #endregion
}
