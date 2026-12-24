using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Install;

namespace Bastion.Windows.Unlock;

/// <summary>
/// Finds holders by running the helper (Bastion.Agent --find-holders) next to the app and
/// reading what it reports, line by line. The helper does everything that can block; the app
/// only waits, and never longer than <see cref="TotalLimit"/> in all, or longer than
/// <see cref="SilenceLimit"/> without a line. Then the helper is ended and the holders found
/// so far come back marked incomplete.
///
/// Each holder is opened here as soon as its line arrives and kept open, and a process whose
/// start time differs from the one the helper saw is left out, so actions reach the process
/// that was listed and no other.
/// </summary>
public sealed class WindowsHolderFinder : IHolderFinder
{
    #region Static Fields
    public static readonly TimeSpan TotalLimit = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(2);
    #endregion

    #region Fields
    private readonly string helperPath;
    private readonly IReadOnlyList<string> helperArguments;
    private readonly TimeSpan totalLimit;
    private readonly TimeSpan silenceLimit;
    #endregion

    public WindowsHolderFinder() : this(Path.Join(AppContext.BaseDirectory, InstallLocation.AgentFileName), [], TotalLimit, SilenceLimit)
    {
    }

    /// <summary>
    /// A finder that runs another helper; the lookup arguments follow the given ones. For tests.
    /// </summary>
    public WindowsHolderFinder(string helperPath, IReadOnlyList<string> helperArguments, TimeSpan totalLimit, TimeSpan silenceLimit)
    {
        this.helperPath = helperPath;
        this.helperArguments = helperArguments;
        this.totalLimit = totalLimit;
        this.silenceLimit = silenceLimit;
    }

    #region Public Methods
    public async Task<HolderSearch> FindAsync(string finalPath, bool isFolder, CancellationToken cancellationToken)
    {
        ProcessStartInfo start = new ProcessStartInfo(helperPath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = new UTF8Encoding(false) };

        foreach (string argument in helperArguments)
            start.ArgumentList.Add(argument);

        start.ArgumentList.Add(HolderLookup.Switch);
        start.ArgumentList.Add(finalPath);

        if (isFolder)
            start.ArgumentList.Add(HolderLookup.FolderSwitch);

        Process? helper;

        try
        {
            helper = Process.Start(start);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            return new HolderSearch([], HolderSearchStatus.Failed);
        }

        if (helper == null)
            return new HolderSearch([], HolderSearchStatus.Failed);

        using (helper)
        {
            List<IHeldProcess> holders = [];
            HolderSearchStatus status = await ReadAsync(helper, holders, cancellationToken);
            End(helper);

            // A helper that ended without saying it finished found only part of the answer.
            if (status == HolderSearchStatus.Failed && holders.Count > 0)
                status = HolderSearchStatus.Incomplete;

            return new HolderSearch(holders, status);
        }
    }
    #endregion

    #region Private Methods
    private async Task<HolderSearchStatus> ReadAsync(Process helper, List<IHeldProcess> holders, CancellationToken cancellationToken)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        bool free = false;

        while (true)
        {
            TimeSpan left = totalLimit - elapsed.Elapsed;

            if (left <= TimeSpan.Zero)
                return HolderSearchStatus.Incomplete;

            string? line;

            try
            {
                line = await helper.StandardOutput.ReadLineAsync(cancellationToken).AsTask().WaitAsync(left < silenceLimit ? left : silenceLimit, cancellationToken);
            }
            catch (TimeoutException)
            {
                return HolderSearchStatus.Incomplete;
            }
            catch (IOException)
            {
                return HolderSearchStatus.Failed;
            }

            if (line == null)
                return free ? HolderSearchStatus.Complete : HolderSearchStatus.Failed;

            switch (KindOf(line))
            {
                case HolderLookup.KindFree:
                    free = true;
                    break;
                case HolderLookup.KindHolder:
                    IHeldProcess? holder = OpenHolder(line);

                    if (holder != null)
                        holders.Add(holder);

                    break;
                case HolderLookup.KindDone:
                    return HolderSearchStatus.Complete;
                case HolderLookup.KindIncomplete:
                    return HolderSearchStatus.Incomplete;
            }
        }
    }
    #endregion

    #region Static Methods
    private static string? KindOf(string line)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line);
            return document.RootElement.TryGetProperty("kind", out JsonElement kind) && kind.ValueKind == JsonValueKind.String ? kind.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static WindowsHeldProcess? OpenHolder(string line)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line);
            JsonElement root = document.RootElement;
            int processId = root.GetProperty("pid").GetInt32();
            long startTime = root.GetProperty("start").GetInt64();
            string? name = root.GetProperty("name").GetString();
            string? serviceName = root.GetProperty("service").GetString();
            bool isCritical = root.GetProperty("critical").GetBoolean();

            if (processId <= 0)
                return null;

            return WindowsHeldProcess.Open(processId, startTime, name, serviceName, isCritical);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Ends the helper and anything it started if it is still running.
    /// </summary>
    private static void End(Process helper)
    {
        try
        {
            if (!helper.HasExited)
                helper.Kill(true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // It ended on its own in the meantime.
        }
    }
    #endregion
}
