using System.ComponentModel;
using System.Diagnostics;
using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Updates;

/// <summary>
/// Starts the checked setup program without its windows. It runs with Bastion's own
/// administrator rights, so Windows asks nothing more; it closes Bastion through the close
/// request, installs, and opens Bastion again because of /OPENBASTION. Its log goes beside
/// it in the updates folder.
/// </summary>
public sealed class SetupLauncher : ISetupLauncher
{
    #region Constants
    public const string Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /OPENBASTION";
    private const string LogName = "setup.log";
    #endregion

    #region Public Methods
    public void Start(string setupPath)
    {
        string folder = Path.GetDirectoryName(setupPath) ?? string.Empty;
        ProcessStartInfo start = new ProcessStartInfo(setupPath, Arguments + " /LOG=\"" + Path.Join(folder, LogName) + "\"")
        {
            UseShellExecute = false,
            WorkingDirectory = folder
        };

        try
        {
            using Process? process = Process.Start(start);

            if (process == null)
                throw new UpdateException(UpdateProblem.SetupNotStarted, "Windows did not start " + setupPath + ".");
        }
        catch (Win32Exception exception)
        {
            throw new UpdateException(UpdateProblem.SetupNotStarted, exception.Message, exception);
        }
    }
    #endregion
}
