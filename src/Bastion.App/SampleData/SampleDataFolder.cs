using Bastion.Core.Interfaces;

namespace Bastion.App.SampleData;

/// <summary>
/// The data folder in sample data mode: a new empty folder of its own, removed when the
/// app closes, so settings, journals and plans never touch Bastion's real data.
/// </summary>
public sealed class SampleDataFolder : IAppDataFolder
{
    #region Properties
    public string Root { get; }
    #endregion

    public SampleDataFolder()
    {
        Root = Path.Join(Path.GetTempPath(), "Bastion Tweaker sample " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    #region Public Methods
    public string GetFolder(string name)
    {
        string path = Path.Join(Root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>
    /// Removes the folder and everything the sample session wrote into it.
    /// </summary>
    public void Remove()
    {
        try
        {
            Directory.Delete(Root, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left for Windows to clear with the other temporary files.
        }
    }
    #endregion
}
