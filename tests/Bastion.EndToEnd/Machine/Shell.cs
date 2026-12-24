using System.Diagnostics;
using System.Text;
using Bastion.EndToEnd.Running;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Runs a Windows tool such as sc.exe, schtasks.exe or git and returns what it printed.
/// </summary>
public static class Shell
{
    #region Constants
    private static readonly TimeSpan DefaultLimit = TimeSpan.FromMinutes(2);
    #endregion

    #region Static Methods
    public static ShellResult Run(string fileName, IEnumerable<string> arguments, string? workingDirectory = null, TimeSpan? timeout = null, IDictionary<string, string>? environment = null)
    {
        ProcessStartInfo start = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (workingDirectory != null)
            start.WorkingDirectory = workingDirectory;

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        if (environment != null)
        {
            foreach (KeyValuePair<string, string> pair in environment)
            {
                start.Environment[pair.Key] = pair.Value;
            }
        }

        using Process process = Process.Start(start) ?? throw new StepFailedException($"{fileName} did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeout ?? DefaultLimit))
        {
            process.Kill(true);
            throw new StepFailedException($"{Path.GetFileName(fileName)} {string.Join(' ', start.ArgumentList)} did not finish in time.");
        }

        return new ShellResult(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }

    public static ShellResult Run(string fileName, params string[] arguments)
    {
        return Run(fileName, arguments, null, null, null);
    }

    /// <summary>
    /// Runs the tool and fails the step when it does not succeed.
    /// </summary>
    public static string Require(string fileName, params string[] arguments)
    {
        ShellResult result = Run(fileName, arguments);

        if (result.ExitCode != 0)
            throw new StepFailedException($"{Path.GetFileName(fileName)} {string.Join(' ', arguments)} failed with {result.ExitCode}: {result.Error.Trim()} {result.Output.Trim()}");

        return result.Output;
    }
    #endregion
}
