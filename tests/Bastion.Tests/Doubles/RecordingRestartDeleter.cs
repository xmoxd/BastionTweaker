using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Stands in for deleting at restart, so no test ever schedules a real deletion. It
/// remembers each path and accepts it unless told to refuse.
/// </summary>
public sealed class RecordingRestartDeleter : IRestartDeleter
{
    #region Properties
    public List<string> Paths { get; } = [];

    public bool Accepts { get; set; } = true;
    #endregion

    #region Public Methods
    public bool ScheduleDelete(string path)
    {
        if (!Accepts)
            return false;

        Paths.Add(path);
        return true;
    }
    #endregion
}
