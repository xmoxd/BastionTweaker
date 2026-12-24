using System.Diagnostics;

namespace Bastion.Windows.Processes;

/// <summary>
/// A program that was started with its output streams redirected: the process to wait
/// for and stop, and readers for standard output and standard error.
/// </summary>
internal sealed class StartedProcess : IDisposable
{
    #region Properties
    public Process Process { get; }

    public StreamReader Output { get; }

    public StreamReader Error { get; }
    #endregion

    public StartedProcess(Process process, StreamReader output, StreamReader error)
    {
        Process = process;
        Output = output;
        Error = error;
    }

    #region Interface Implementations
    public void Dispose()
    {
        Output.Dispose();
        Error.Dispose();
        Process.Dispose();
    }
    #endregion
}
