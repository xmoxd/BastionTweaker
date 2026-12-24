using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Machine;

/// <summary>
/// Reads fixed drives from <see cref="DriveInfo"/>. A drive that stops answering while it
/// is read is left out.
/// </summary>
public sealed class DriveSummaryProvider : IDriveSummaryProvider
{
    #region Public Methods
    public IReadOnlyList<DriveSummary> GetDrives()
    {
        List<DriveSummary> drives = [];

        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            DriveSummary? summary = TryRead(drive);

            if (summary != null)
                drives.Add(summary);
        }

        return drives;
    }
    #endregion

    #region Static Methods
    private static DriveSummary? TryRead(DriveInfo drive)
    {
        try
        {
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                return null;

            return new DriveSummary { RootPath = drive.Name, Label = drive.VolumeLabel, TotalSize = drive.TotalSize, FreeSpace = drive.TotalFreeSpace };
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
    #endregion
}
