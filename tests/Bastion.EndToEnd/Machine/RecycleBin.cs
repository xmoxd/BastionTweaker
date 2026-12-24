using System.Security.Principal;
using System.Text;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// The signed-in user's Recycle Bin on a drive, read from its folder: every deleted item
/// has a $I file that holds its original path.
/// </summary>
public static class RecycleBin
{
    #region Static Methods
    public static bool Holds(string originalPath)
    {
        string root = Path.GetPathRoot(originalPath) ?? string.Empty;
        string sid = WindowsIdentity.GetCurrent().User?.Value ?? string.Empty;
        string folder = Path.Join(root, "$Recycle.Bin", sid);

        if (!Directory.Exists(folder))
            return false;

        byte[] wanted = Encoding.Unicode.GetBytes(originalPath);

        foreach (string info in Directory.EnumerateFiles(folder, "$I*"))
        {
            byte[] content = File.ReadAllBytes(info);

            if (content.AsSpan().IndexOf(wanted) >= 0)
                return true;
        }

        return false;
    }
    #endregion
}
