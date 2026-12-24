using System.Diagnostics;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Processes;

/// <summary>
/// Starts a windowed program, such as File Explorer, with the signed-in user's own rights:
/// as Bastion does when it is not elevated, and with the shell's non-elevated token when it
/// is. A program that cannot be started with the user's rights is not started at all.
/// </summary>
public sealed class UserRightsLauncher
{
    #region Fields
    private readonly IElevationService elevationService;
    #endregion

    public UserRightsLauncher(IElevationService elevationService)
    {
        this.elevationService = elevationService;
    }

    #region Public Methods
    /// <summary>
    /// Starts the program and returns without waiting for it. The arguments are passed
    /// exactly as written. Throws <see cref="UserRightsUnavailableException"/> when Bastion
    /// is elevated and the user's own rights cannot be had.
    /// </summary>
    public void Start(string fileName, string arguments)
    {
        if (elevationService.IsProcessElevated())
        {
            ShellTokenProcessStarter.StartWindowed(ResolveSystemProgram(fileName), arguments);
            return;
        }

        using Process? process = Process.Start(new ProcessStartInfo { FileName = fileName, Arguments = arguments, UseShellExecute = false });
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The user-token start does not search PATH, so a bare Windows program name is
    /// given its full path in the Windows folder.
    /// </summary>
    private static string ResolveSystemProgram(string fileName)
    {
        if (Path.IsPathFullyQualified(fileName))
            return fileName;

        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.Windows), fileName);
    }
    #endregion
}
