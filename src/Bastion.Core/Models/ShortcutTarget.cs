namespace Bastion.Core.Models;

/// <summary>
/// What a .lnk shortcut runs: the program it points to and the arguments it passes.
/// </summary>
public sealed record ShortcutTarget(string Path, string Arguments)
{
    #region Properties
    /// <summary>
    /// The command line the shortcut starts, written the way a Run key holds one.
    /// </summary>
    public string CommandLine
    {
        get
        {
            return Arguments.Length == 0 ? Path : $"\"{Path}\" {Arguments}";
        }
    }
    #endregion
}
