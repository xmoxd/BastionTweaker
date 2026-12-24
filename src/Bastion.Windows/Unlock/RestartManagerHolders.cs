using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.RestartManager;

namespace Bastion.Windows.Unlock;

/// <summary>
/// Asks Windows' Restart Manager which processes and services use a set of files. It sees
/// what Windows Installer would see, names apps by their friendly names and services by
/// their short names, but it only knows files, so a folder is asked about through the files
/// inside it.
/// </summary>
internal static unsafe class RestartManagerHolders
{
    #region Constants
    private const int MoreData = 234;
    private const int MostRegisteredFiles = 1000;
    #endregion

    #region Static Methods
    internal static IReadOnlyList<RestartManagerHolder> Find(IReadOnlyList<string> files)
    {
        if (files.Count == 0)
            return [];

        char* sessionKey = stackalloc char[(int)PInvoke.CCH_RM_SESSION_KEY + 1];

        uint session;

        if (PInvoke.RmStartSession(&session, 0, new PWSTR(sessionKey)) != WIN32_ERROR.ERROR_SUCCESS)
            return [];

        try
        {
            List<string> registered = files.Take(MostRegisteredFiles).ToList();
            List<nint> names = [];

            try
            {
                foreach (string file in registered)
                    names.Add(System.Runtime.InteropServices.Marshal.StringToHGlobalUni(file));

                fixed (nint* nameArray = names.ToArray())
                {
                    if (PInvoke.RmRegisterResources(session, (uint)names.Count, (PCWSTR*)nameArray, 0, null, 0, null) != WIN32_ERROR.ERROR_SUCCESS)
                        return [];
                }
            }
            finally
            {
                foreach (nint name in names)
                    System.Runtime.InteropServices.Marshal.FreeHGlobal(name);
            }

            return ReadList(session);
        }
        finally
        {
            PInvoke.RmEndSession(session);
        }
    }

    private static List<RestartManagerHolder> ReadList(uint session)
    {
        uint needed = 0;
        uint count = 0;
        uint reasons;
        WIN32_ERROR result = PInvoke.RmGetList(session, &needed, &count, null, &reasons);

        if (result != WIN32_ERROR.ERROR_SUCCESS && (int)result != MoreData)
            return [];

        if (needed == 0)
            return [];

        RM_PROCESS_INFO[] information = new RM_PROCESS_INFO[needed + 4];
        count = (uint)information.Length;

        fixed (RM_PROCESS_INFO* buffer = information)
        {
            if (PInvoke.RmGetList(session, &needed, &count, buffer, &reasons) != WIN32_ERROR.ERROR_SUCCESS)
                return [];
        }

        List<RestartManagerHolder> holders = [];

        for (int index = 0; index < count; index++)
        {
            RM_PROCESS_INFO entry = information[index];
            long startTime = (long)(((ulong)(uint)entry.Process.ProcessStartTime.dwHighDateTime << 32) | (uint)entry.Process.ProcessStartTime.dwLowDateTime);
            string appName = entry.strAppName.ToString();
            string serviceName = entry.strServiceShortName.ToString();
            bool isService = entry.ApplicationType == RM_APP_TYPE.RmService;
            bool isCritical = entry.ApplicationType == RM_APP_TYPE.RmCritical;
            holders.Add(new RestartManagerHolder((int)entry.Process.dwProcessId, startTime, appName, isService && serviceName.Length > 0 ? serviceName : null, isCritical));
        }

        return holders;
    }
    #endregion
}

/// <summary>
/// One process or service the Restart Manager reported, with its start time as a FILETIME.
/// </summary>
internal sealed record RestartManagerHolder(int ProcessId, long StartTime, string Name, string? ServiceName, bool IsCritical);
