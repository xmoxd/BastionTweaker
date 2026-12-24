using System.ComponentModel;
using System.Diagnostics;
using Bastion.Agent.Interfaces;

namespace Bastion.Agent.Hosting;

/// <summary>
/// Relaunches the agent through the shell's "runas" verb, which shows the User Account
/// Control prompt. The elevated agent runs in its own console window; its exit code is
/// passed back. When the agent was started through the dotnet host, the host is started
/// again with the agent's assembly.
/// </summary>
public sealed class ProcessElevatedRelauncher : IElevatedRelauncher
{
    #region Constants
    private const string RunAsVerb = "runas";
    private const string DotNetHostName = "dotnet";
    private const int ConsentDeclinedError = 1223;
    #endregion

    #region Public Methods
    public async Task<int?> RelaunchElevatedAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        string processPath = Environment.ProcessPath ?? throw new InvalidOperationException("The agent's own path is unknown, so it cannot be relaunched.");
        ProcessStartInfo startInfo = new ProcessStartInfo(processPath) { UseShellExecute = true, Verb = RunAsVerb };

        if (string.Equals(Path.GetFileNameWithoutExtension(processPath), DotNetHostName, StringComparison.OrdinalIgnoreCase))
            startInfo.ArgumentList.Add(typeof(ProcessElevatedRelauncher).Assembly.Location);

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("The elevated agent did not start.");
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ConsentDeclinedError)
        {
            return null;
        }
    }
    #endregion
}
