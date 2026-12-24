namespace Bastion.Core.Models;

/// <summary>
/// The places and programs the unlock policy protects on this PC.
/// </summary>
public sealed class UnlockLocations
{
    #region Properties
    public required string WindowsDirectory { get; init; }

    public IReadOnlyList<string> ProgramFilesFolders { get; init; } = [];

    public IReadOnlyList<ProtectedFolder> ProtectedFolders { get; init; } = [];

    /// <summary>
    /// Bastion's own folders: its data folder, the installed folder and the running folder.
    /// </summary>
    public IReadOnlyList<string> BastionFolders { get; init; } = [];

    public int BastionProcessId { get; init; }

    /// <summary>
    /// Folders of the installed antivirus products, from Windows Security Center.
    /// </summary>
    public IReadOnlyList<string> AntivirusFolders { get; init; } = [];
    #endregion
}
