using System.Diagnostics;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Looks four times a second for TCP connections owned by any Bastion process while the
/// personal steps run, and remembers each one it sees. The vault never uses the network,
/// so a single connection is a failure.
/// </summary>
public static class NetworkWatch
{
    #region Constants
    private const string RunnerName = "Bastion.EndToEnd";
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);
    #endregion

    #region Static Fields
    private static readonly object gate = new object();
    private static readonly List<string> seen = [];
    private static Timer? timer;
    #endregion

    #region Static Methods
    public static void Start()
    {
        lock (gate)
        {
            timer ??= new Timer(_ => Look(), null, TimeSpan.Zero, Interval);
        }
    }

    public static void Stop()
    {
        lock (gate)
        {
            timer?.Dispose();
            timer = null;
        }
    }

    /// <summary>
    /// What was seen since the last call, emptied as it is read.
    /// </summary>
    public static IReadOnlyList<string> Take()
    {
        lock (gate)
        {
            List<string> copy = [.. seen];
            seen.Clear();
            return copy;
        }
    }

    private static void Look()
    {
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                string name;

                try
                {
                    name = process.ProcessName;
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                if (!name.StartsWith("Bastion", StringComparison.OrdinalIgnoreCase) || string.Equals(name, RunnerName, StringComparison.OrdinalIgnoreCase))
                    continue;

                int connections;

                try
                {
                    connections = NetworkProbe.ConnectionsOf(process.Id);
                }
                catch (IOException exception)
                {
                    lock (gate)
                    {
                        if (seen.Count < 20)
                            seen.Add($"the TCP table could not be read: {exception.Message}");
                    }

                    return;
                }

                if (connections == 0)
                    continue;

                lock (gate)
                {
                    string entry = $"{name} ({process.Id}) had {connections} connections at {DateTime.Now:HH:mm:ss}";

                    if (seen.Count < 20)
                        seen.Add(entry);
                }
            }
        }
    }
    #endregion
}
