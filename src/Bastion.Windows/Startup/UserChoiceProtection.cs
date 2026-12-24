using System.Management;
using System.Runtime.InteropServices;
using Bastion.Core.Enums;

namespace Bastion.Windows.Startup;

/// <summary>
/// Windows' User Choice Protection Driver (UCPD.sys) refuses writes to a few registry values
/// from every program but Windows' own, administrators included, while it runs. Opening the
/// key for writing still succeeds, so the values it guards are named here and a tweak that
/// writes one is not offered while the driver runs.
/// </summary>
public sealed class UserChoiceProtection
{
    #region Constants
    private const string DriverQuery = "SELECT State FROM Win32_SystemDriver WHERE Name = 'UCPD'";
    private const string RunningState = "Running";
    #endregion

    #region Static Fields
    private static readonly (RegistryRoot Root, string KeyPath, string ValueName)[] guardedValues =
    [
        (RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests"),
    ];
    #endregion

    #region Fields
    private readonly Func<bool> isDriverRunning;
    #endregion

    public UserChoiceProtection() : this(IsDriverRunning)
    {
    }

    public UserChoiceProtection(Func<bool> isDriverRunning)
    {
        this.isDriverRunning = isDriverRunning;
    }

    #region Public Methods
    /// <summary>
    /// True when the driver guards the value and is running, so a write would be refused.
    /// </summary>
    public bool Guards(RegistryRoot root, string keyPath, string valueName)
    {
        bool isGuarded = guardedValues.Any(guarded => guarded.Root == root && string.Equals(guarded.KeyPath, keyPath.Trim('\\'), StringComparison.OrdinalIgnoreCase) && string.Equals(guarded.ValueName, valueName, StringComparison.OrdinalIgnoreCase));
        return isGuarded && isDriverRunning();
    }
    #endregion

    #region Static Methods
    private static bool IsDriverRunning()
    {
        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher(DriverQuery);
            using ManagementObjectCollection drivers = searcher.Get();
            return drivers.Cast<ManagementBaseObject>().Any(driver => string.Equals(driver["State"] as string, RunningState, StringComparison.OrdinalIgnoreCase));
        }
        catch (ManagementException)
        {
            return false;
        }
        catch (COMException)
        {
            return false;
        }
    }
    #endregion
}
