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
