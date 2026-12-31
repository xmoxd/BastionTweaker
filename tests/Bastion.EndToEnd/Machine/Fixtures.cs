using System.Diagnostics;
using Bastion.EndToEnd.Running;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Starts the runner's own fixture programs (see FixtureProgram) and writes their command
/// lines for startup entries, services and uninstall entries.
/// </summary>
public static class Fixtures
{
    #region Constants
    private static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(30);
    private const long Megabyte = 1024L * 1024L;
    #endregion

    #region Static Methods
    /// <summary>
    /// The command line that runs a fixture, quoted for the registry, a task or a service.
    /// </summary>
    public static string CommandLine(RunPaths paths, params string[] arguments)
    {
        return $"{Quote(paths.RunnerExe)} fixture {string.Join(' ', arguments.Select(Quote))}";
    }

    public static string Arguments(params string[] arguments)
    {
        return $"fixture {string.Join(' ', arguments.Select(Quote))}";
    }

    public static Process Start(RunPaths paths, params string[] arguments)
    {
        ProcessStartInfo start = new ProcessStartInfo(paths.RunnerExe, Arguments(arguments)) { UseShellExecute = false, CreateNoWindow = true };
        return Process.Start(start) ?? throw new StepFailedException("The fixture program did not start.");
    }

    /// <summary>
    /// Starts "memory" from a copy of the runner named after the test app, with a window
    /// titled windowTitle or without one, and waits until the memory is in use. The copy
    /// sits next to the runner, so it runs, and has no resources, so its name is its file
    /// name: Bastion tells apps apart by path and names them by description, and the runner
    /// itself must never share either with the app Bastion is asked to close or end.
    /// </summary>
    public static Process HoldMemory(RunPaths paths, string appName, int megabytes, string? windowTitle = null)
    {
        string copy = Path.Join(paths.Runner, $"{appName}.exe");
        File.Copy(paths.RunnerExe, copy, true);
        StripResources(copy);

        string description = FileVersionInfo.GetVersionInfo(copy).FileDescription ?? string.Empty;

        if (description.Trim().Length > 0)
            throw new StepFailedException($"{copy} still describes itself as '{description}'.");

        string size = megabytes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string arguments = windowTitle == null ? Arguments("memory", "--megabytes", size) : Arguments("memory", "--megabytes", size, "--window", windowTitle);
        ProcessStartInfo start = new ProcessStartInfo(copy, arguments) { UseShellExecute = false, CreateNoWindow = true };
        Process process = Process.Start(start) ?? throw new StepFailedException($"{appName} did not start.");
        Stopwatch watch = Stopwatch.StartNew();

        while (true)
        {
            process.Refresh();

            if (process.HasExited)
                throw new StepFailedException($"{appName} ended with code {process.ExitCode} before its memory was in use.");

            if (process.PrivateMemorySize64 >= megabytes * Megabyte && (windowTitle == null || process.MainWindowHandle != IntPtr.Zero))
                return process;

            if (watch.Elapsed > HoldLimit)
                throw new StepFailedException($"{appName} did not have {megabytes} MB in use within {HoldLimit.TotalSeconds:0} s.");

            Thread.Sleep(200);
        }
    }

    private static void StripResources(string file)
    {
        IntPtr update = NativeMethods.BeginUpdateResourceW(file, true);

        if (update == IntPtr.Zero || !NativeMethods.EndUpdateResourceW(update, false))
            throw new StepFailedException($"The resources of {file} could not be removed (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}).");
    }

    /// <summary>
    /// Starts "hold" on the file and waits until the file really is held.
    /// </summary>
    public static Process Hold(RunPaths paths, string file, string? windowTitle = null)
    {
        Process process = windowTitle == null ? Start(paths, "hold", "--file", file) : Start(paths, "hold", "--file", file, "--window", windowTitle);
        WaitUntilHeld(file, process);
        return process;
    }

    public static void WaitUntilHeld(string file, Process process)
    {
        Stopwatch watch = Stopwatch.StartNew();

        while (!IsHeld(file))
        {
            if (process.HasExited)
                throw new StepFailedException($"The program holding {file} ended with code {process.ExitCode}.");

            if (watch.Elapsed > HoldLimit)
                throw new StepFailedException($"{file} was not held within {HoldLimit.TotalSeconds:0} s.");

            Thread.Sleep(200);
        }
    }

    public static bool IsHeld(string file)
    {
        if (!File.Exists(file))
            return false;

        try
        {
            using FileStream probe = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    public static void Stop(Process? process)
    {
        if (process == null)
            return;

        try
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit(10000);
            }
        }
        catch (InvalidOperationException)
        {
            // It had already ended.
        }

        process.Dispose();
    }

    private static string Quote(string value)
    {
        return value.Contains(' ', StringComparison.Ordinal) || value.Length == 0 ? $"\"{value}\"" : value;
    }
    #endregion
}
