using System.Text;

namespace Bastion.Windows.Processes;

/// <summary>
/// Starts a command-line program without a window, with standard output and standard
/// error redirected. The process runner waits for it, reads it and stops it.
/// </summary>
internal interface IProcessStarter
{
    public StartedProcess Start(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, Encoding? outputEncoding);
}
