using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.ServiceProcess;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Whether this machine can take the two tweaks Bastion hides where Windows cannot apply
/// them, worked out the runner's own way: hibernation from the power manager's
/// capabilities, and the Widgets policy from whether Windows' User Choice Protection driver
/// is running (it refuses that value to every program but Windows itself) and whether the
/// policy key, or the nearest parent that exists, opens for writing.
/// </summary>
public static class TweakAvailability
{
    #region Constants
    private const int CapabilitiesSize = 128;
    private const int SystemS4Offset = 6;
    private const int HiberFilePresentOffset = 8;
    private const string WidgetsPolicyKey = @"SOFTWARE\Policies\Microsoft\Dsh";
    private const string UserChoiceProtectionDriver = "UCPD";
    #endregion

    #region Static Methods
    public static bool CanHibernate()
    {
        byte[] capabilities = new byte[CapabilitiesSize];

        if (!GetPwrCapabilities(capabilities))
            return false;

        return capabilities[SystemS4Offset] != 0 && capabilities[HiberFilePresentOffset] != 0;
    }

    public static bool IsUserChoiceProtectionRunning()
    {
        ServiceController[] drivers = ServiceController.GetDevices();

        try
        {
            return drivers.Any(driver => string.Equals(driver.ServiceName, UserChoiceProtectionDriver, StringComparison.OrdinalIgnoreCase) && driver.Status == ServiceControllerStatus.Running);
        }
        finally
        {
            foreach (ServiceController driver in drivers)
                driver.Dispose();
        }
    }

    public static bool CanWriteWidgetsPolicy()
    {
        if (IsUserChoiceProtectionRunning())
            return false;

        using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        string current = WidgetsPolicyKey;
        RegistryRights rights = RegistryRights.SetValue;

        try
        {
            while (current.Length > 0)
            {
                using (RegistryKey? key = machine.OpenSubKey(current, RegistryKeyPermissionCheck.ReadWriteSubTree, rights))
                {
                    if (key != null)
                        return true;
                }

                int separator = current.LastIndexOf('\\');
                current = separator < 0 ? string.Empty : current[..separator];
                rights = RegistryRights.CreateSubKey;
            }

            return true;
        }
        catch (SecurityException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool GetPwrCapabilities([Out] byte[] capabilities);
    #endregion
}
