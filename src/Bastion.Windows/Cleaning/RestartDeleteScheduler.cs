using Bastion.Core.Interfaces;
using Windows.Win32;
using Windows.Win32.Storage.FileSystem;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Asks Windows to delete a file at the next restart with MoveFileEx and
/// MOVEFILE_DELAY_UNTIL_REBOOT. Windows keeps that list in a machine-wide setting only
/// administrators may change, so it is asked only when Bastion runs elevated.
/// </summary>
public sealed class RestartDeleteScheduler : IRestartDeleter
{
    #region Fields
    private readonly IElevationService elevationService;
    #endregion

    public RestartDeleteScheduler(IElevationService elevationService)
    {
        this.elevationService = elevationService;
    }

    #region Public Methods
    public bool ScheduleDelete(string path)
    {
        if (!elevationService.IsProcessElevated())
            return false;

        return PInvoke.MoveFileEx(path, null, MOVE_FILE_FLAGS.MOVEFILE_DELAY_UNTIL_REBOOT);
    }
    #endregion
}
