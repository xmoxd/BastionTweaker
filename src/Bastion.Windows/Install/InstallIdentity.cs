namespace Bastion.Windows.Install;

/// <summary>
/// The names the setup program registers Bastion Tweaker under, all under
/// HKEY_LOCAL_MACHINE and the all-users Start menu, which only administrators can change.
/// installer/BastionTweaker.iss writes the same values; the two must stay in step.
/// </summary>
public static class InstallIdentity
{
    #region Constants
    public const string DisplayName = "Bastion Tweaker";
    public const string Publisher = "xmoxd";

    /// <summary>
    /// The notification identity, so Windows shows the name and icon.
    /// </summary>
    public const string AppUserModelId = "BastionTweaker.Bastion";

    /// <summary>
    /// The link the notification's Open button uses. Windows starts
    /// "BastionTweaker.exe --link &lt;link&gt;", and only a page name from a fixed list is read from it.
    /// </summary>
    public const string Protocol = "bastion-tweaker";

    /// <summary>
    /// The Installed apps entry the setup program writes: its AppId with "_is1".
    /// </summary>
    public const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker_is1";

    /// <summary>
    /// The entry the in-app installer of 0.5 and earlier wrote; setup removes it.
    /// </summary>
    public const string OlderUninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker";
    #endregion
}
