using Bastion.Core.Interfaces;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Security;

namespace Bastion.Windows.Install;

/// <summary>
/// Program Files\Bastion Tweaker, the only place automatic scans and the sign-in task run
/// Bastion from. It counts as installed only when the agent is there and the folder lets
/// only administrators and SYSTEM write.
/// </summary>
public sealed class InstallLocation : IInstallLocation
{
    #region Constants
    public const string FolderName = "Bastion Tweaker";
    public const string AgentFileName = "Bastion.Agent.exe";
    public const string BackgroundFileName = "Bastion.Background.exe";
    #endregion

    #region Fields
    private readonly string runningFolder;
    #endregion

    #region Properties
    public string InstalledFolder { get; }
    #endregion

    public InstallLocation() : this(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), FolderName), AppContext.BaseDirectory)
    {
    }

    public InstallLocation(string installedFolder, string runningFolder)
    {
        InstalledFolder = installedFolder;
        this.runningFolder = runningFolder;
    }

    #region Public Methods
    public bool IsInstalled()
    {
        if (!Directory.Exists(InstalledFolder) || !File.Exists(Path.Join(InstalledFolder, AgentFileName)) || !File.Exists(Path.Join(InstalledFolder, BackgroundFileName)))
            return false;

        try
        {
            TrustedDataFolder.Verify(InstalledFolder);
            return true;
        }
        catch (TrustedStorageException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public bool IsRunningInstalled()
    {
        return IsInstalled() && IsSameFolder(runningFolder, InstalledFolder);
    }

    /// <summary>
    /// Checks the whole installed folder against the running app's file list, so the agent
    /// the scheduled tasks start is the one this build was made with.
    /// </summary>
    public string? FindAgentProblem()
    {
        IntegrityManifest? manifest = IntegrityManifest.Running;

        if (manifest == null)
            return "This copy of Bastion has no list of its files to check the installed agent against.";

        if (!IsInstalled())
            return "Bastion Tweaker is not installed.";

        try
        {
            return PackageVerifier.FindMismatch(InstalledFolder, manifest);
        }
        catch (IOException exception)
        {
            return exception.Message;
        }
        catch (UnauthorizedAccessException exception)
        {
            return exception.Message;
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Compares the folders as Windows resolves them, so a link to the installed folder
    /// is not the installed folder.
    /// </summary>
    public static bool IsSameFolder(string first, string second)
    {
        string? resolvedFirst = FinalPath.TryResolve(first);
        string? resolvedSecond = FinalPath.TryResolve(second);

        if (resolvedFirst == null || resolvedSecond == null)
            return false;

        return string.Equals(Path.TrimEndingDirectorySeparator(resolvedFirst), Path.TrimEndingDirectorySeparator(resolvedSecond), StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)), StringComparison.OrdinalIgnoreCase);
    }
    #endregion
}
