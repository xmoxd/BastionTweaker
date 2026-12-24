using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.UserFiles;

/// <summary>
/// Sets aside a file in the person's own profile that cannot be read, with that person's
/// rights, the same way <see cref="DataFiles"/> does in Bastion's data folder. Outside the
/// app nothing is renamed and the caller carries on without the file.
/// </summary>
internal static class PersonalDataFiles
{
    #region Static Methods
    /// <summary>
    /// True when the file was set aside and reported.
    /// </summary>
    public static bool SetAside(IDesktopUserRights rights, string folder, string fileName, DataKind kind, string problem, IDataResetLog resets)
    {
        if (!resets.MaySetAside)
            return false;

        DateTimeOffset at = DateTimeOffset.UtcNow;
        (string path, string? target) = rights.Run(() =>
        {
            string root = SafeUserFiles.EnsureFolder(folder);
            string file = Path.Join(root, fileName);

            if (!SafeUserFiles.IsFile(file, root))
                return (file, (string?)null);

            string destination = DataFiles.SetAsidePath(file, at);
            File.Move(file, destination, false);
            return (file, destination);
        });

        if (target == null)
            return false;

        resets.Report(new DataReset { Kind = kind, FilePath = path, SetAsidePath = target, Problem = problem, At = at });
        return true;
    }
    #endregion
}
