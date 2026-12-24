namespace Bastion.Core.Interfaces;

/// <summary>
/// Where Bastion keeps its own data, such as clean plans, journals, tweak state and
/// settings. On Windows this is %ProgramData%\Bastion Tweaker, which only administrators
/// and SYSTEM can change; tests use a temporary folder.
/// </summary>
public interface IAppDataFolder
{
    /// <summary>
    /// Returns the full path of the named subfolder, creating it when needed.
    /// </summary>
    public string GetFolder(string name);
}
