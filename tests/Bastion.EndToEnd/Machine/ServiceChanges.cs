using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Security.Principal;
using System.ServiceProcess;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Who changed a service's start type. Windows writes event 7040 to the System log for each
/// change, with the account that made it, so a change Windows made itself can be told apart
/// from one Bastion made.
/// </summary>
public static class ServiceChanges
{
    #region Constants
    private const int StartTypeChanged = 7040;
    private const string ServiceControlManager = "Service Control Manager";
    #endregion

    #region Static Methods
    /// <summary>
    /// True when every start type change of the service since the time was made by the
    /// operating system itself, and there was at least one.
    /// </summary>
    public static bool OnlyWindowsChanged(string serviceName, DateTime sinceUtc)
    {
        string displayName = DisplayNameOf(serviceName);
        string since = sinceUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        string query = $"*[System[Provider[@Name='{ServiceControlManager}'] and (EventID={StartTypeChanged}) and TimeCreated[@SystemTime>='{since}']]]";
        int changes = 0;

        using EventLogReader reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, query));

        for (EventRecord? record = reader.ReadEvent(); record != null; record = reader.ReadEvent())
        {
            using (record)
            {
                string name = record.Properties.Count > 0 ? record.Properties[0].Value?.ToString() ?? string.Empty : string.Empty;

                if (!string.Equals(name, serviceName, StringComparison.OrdinalIgnoreCase) && !string.Equals(name, displayName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (record.UserId == null || !record.UserId.IsWellKnown(WellKnownSidType.LocalSystemSid))
                    return false;

                changes++;
            }
        }

        return changes > 0;
    }

    private static string DisplayNameOf(string serviceName)
    {
        try
        {
            using ServiceController service = new ServiceController(serviceName);
            return service.DisplayName;
        }
        catch (InvalidOperationException)
        {
            return serviceName;
        }
    }
    #endregion
}
