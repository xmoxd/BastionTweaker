namespace Bastion.Core.Models;

/// <summary>
/// The folders of one user profile that storage detectors look in.
/// </summary>
public sealed class UserProfileLocation
{
    #region Properties
    /// <summary>
    /// The account name, taken from the profile folder name.
    /// </summary>
    public required string UserName { get; init; }

    /// <summary>
    /// The profile folder, such as C:\Users\alex.
    /// </summary>
    public required string ProfilePath { get; init; }

    /// <summary>
    /// The profile's local application data folder, such as C:\Users\alex\AppData\Local.
    /// </summary>
    public required string LocalAppDataPath { get; init; }
    #endregion
}
