using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Runs "DISM /English /Online /Cleanup-Image /StartComponentCleanup": Windows' standard
/// component cleanup, the same one the StartComponentCleanup scheduled task runs. Bastion
/// never adds /ResetBase, so updates stay uninstallable. Once DISM has started it is left
/// to finish; it is given hours rather than minutes before it is considered stuck.
/// </summary>
public sealed class DismComponentStoreCleaner : IComponentStoreCleaner
{
    #region Constants
    private const string DismFileName = "dism.exe";
    private const int ElevationRequiredExitCode = 740;
    private const int RestartRequiredExitCode = 3010;
    #endregion

    #region Static Fields
    private static readonly string[] cleanupArguments = ["/English", "/Online", "/Cleanup-Image", "/StartComponentCleanup"];
    private static readonly TimeSpan timeout = TimeSpan.FromHours(4);
    #endregion

    #region Fields
    private readonly IProcessRunner processRunner;
    #endregion

    public DismComponentStoreCleaner(IProcessRunner processRunner)
    {
        this.processRunner = processRunner;
    }

    #region Public Methods
    public async Task CleanAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string dismPath = Path.Join(Environment.SystemDirectory, DismFileName);
        ProcessResult result = await processRunner.RunAsync(dismPath, cleanupArguments, new Dictionary<string, string>(StringComparer.Ordinal), null, timeout, CancellationToken.None);

        if (result.ExitCode == ElevationRequiredExitCode)
            throw new InvalidOperationException("Cleaning up the component store needs administrator rights.");

        if (result.ExitCode != 0 && result.ExitCode != RestartRequiredExitCode)
            throw new InvalidOperationException($"DISM could not clean up the component store (exit code {result.ExitCode}).");
    }
    #endregion
}
