using System.Diagnostics;
using System.Text;

namespace Bastion.Windows.Processes;

/// <summary>
/// Starts a program with this process's own rights through <see cref="Process.Start(ProcessStartInfo)"/>.
/// </summary>
internal sealed class DirectProcessStarter : IProcessStarter
{
    #region Public Methods
    public StartedProcess Start(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, Encoding? outputEncoding)
    {
        ProcessStartInfo startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = workingDirectory ?? string.Empty
        };

        if (outputEncoding != null)
        {
            startInfo.StandardOutputEncoding = outputEncoding;
            startInfo.StandardErrorEncoding = outputEncoding;
        }

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (KeyValuePair<string, string> variable in environment)
        {
            startInfo.Environment[variable.Key] = variable.Value;
        }

        Process process = Process.Start(startInfo) ?? throw new InvalidOperationException($"'{fileName}' could not be started.");
        return new StartedProcess(process, process.StandardOutput, process.StandardError);
    }
    #endregion
}
