namespace Bastion.Core.Enums;

/// <summary>
/// Where the update is, as the Updates section of Settings shows it.
/// </summary>
public enum UpdateState
{
    NotChecked,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Installing,
    CheckFailed,
    DownloadFailed
}
