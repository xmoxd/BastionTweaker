using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Keeps Bastion's data (plans, journal) inside a test fixture instead of the user's
/// local application data folder.
/// </summary>
public sealed class FixedAppDataFolder : IAppDataFolder
{
    #region Fields
    private readonly string root;
    #endregion

    public FixedAppDataFolder(string root)
    {
        this.root = root;
    }

    #region Public Methods
    public string GetFolder(string name)
    {
        string path = Path.Join(root, name);
        Directory.CreateDirectory(path);
        return path;
    }
    #endregion
}
