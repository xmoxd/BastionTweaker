using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The Memory page's sample PC, the same 32 GB machine with 5.8 GB in use that Home shows:
/// five apps worth closing (two with no window), Windows' own programs that are never
/// listed, and Bastion itself. Freeing memory gives back 1.2 GB once; ending an app takes
/// its processes off the list. Nothing on the real PC is read or changed.
/// </summary>
public sealed class SampleMemory : IMemorySystem
{
    #region Constants
    private const long Megabyte = 1L << 20;
    private const long Gigabyte = 1L << 30;
    private const int SampleSession = 1;
    private const int OwnId = 9000;
    private const long FreedOnce = (long)(1.2 * Gigabyte);
    private const string WindowsRoot = @"C:\Windows";
    #endregion

    #region Fields
    private readonly object gate = new object();
    private readonly List<ProcessMemory> processes;
    private long inUse = (long)(5.8 * Gigabyte);
    private bool isTrimmed;
    #endregion

    #region Properties
    public int CurrentProcessId
    {
        get
        {
            return OwnId;
        }
    }

    public int CurrentSessionId
    {
        get
        {
            return SampleSession;
        }
    }

    public string WindowsFolder
    {
        get
        {
            return WindowsRoot;
        }
    }
    #endregion

    public SampleMemory()
    {
        processes =
        [
            .. App(1100, "contoso.exe", @"C:\Program Files\Contoso\Browser\contoso.exe", "Contoso Browser", true, 31, 2457),
            .. App(1300, "fabrikam.exe", @"C:\Program Files\Fabrikam\Studio\fabrikam.exe", "Fabrikam Studio", true, 4, 1638),
            .. App(1400, "northwind.exe", @"C:\Users\alex\AppData\Local\Northwind\Chat\northwind.exe", "Northwind Chat", false, 6, 820),
            .. App(1500, "tailspin.exe", @"C:\Program Files\Tailspin\Music\tailspin.exe", "Tailspin Music", true, 1, 360),
            .. App(1600, "litware.exe", @"C:\Program Files\Litware\Sync\litware.exe", "Litware Sync", false, 2, 290),
            .. App(1700, "adatum.exe", @"C:\Program Files\Adatum\Notes\adatum.exe", "Adatum Notes", true, 1, 90),
            .. App(2000, "explorer.exe", @"C:\Windows\explorer.exe", "Windows Explorer", true, 1, 210),
            .. App(2100, "SearchHost.exe", @"C:\Windows\SystemApps\MicrosoftWindows.Client.CBS\SearchHost.exe", "Search", false, 1, 180),
            .. App(OwnId, "BastionTweaker.exe", @"C:\Program Files\Bastion Tweaker\BastionTweaker.exe", "Bastion Tweaker", true, 1, 240)
        ];
    }

    #region Public Methods
    public MemoryStatus ReadStatus()
    {
        lock (gate)
        {
            long total = 32 * Gigabyte;
            return new MemoryStatus { TotalBytes = total, AvailableBytes = total - inUse, CachedBytes = (long)(9.4 * Gigabyte) };
        }
    }

    public IReadOnlyList<ProcessMemory> ListProcesses()
    {
        lock (gate)
        {
            return processes.ToList();
        }
    }

    public int ForegroundProcessId()
    {
        return OwnId;
    }

    public bool Trim(int processId, long startTime)
    {
        lock (gate)
        {
            if (!isTrimmed)
            {
                isTrimmed = true;
                inUse -= FreedOnce;
            }

            return processes.Any(process => process.ProcessId == processId);
        }
    }

    public bool Terminate(int processId, long startTime)
    {
        lock (gate)
        {
            ProcessMemory? process = processes.Find(candidate => candidate.ProcessId == processId && candidate.StartTime == startTime);
            if (process == null)
                return false;

            processes.Remove(process);
            inUse -= process.PrivateBytes;
            return true;
        }
    }
    #endregion

    #region Static Methods
    private static List<ProcessMemory> App(int firstId, string name, string path, string description, bool hasWindow, int count, long megabytes)
    {
        List<ProcessMemory> list = [];
        long each = megabytes * Megabyte / count;

        for (int index = 0; index < count; index++)
            list.Add(new ProcessMemory { ProcessId = firstId + index, StartTime = firstId + index, SessionId = SampleSession, Name = name, Path = path, Description = description, PrivateBytes = each, HasWindow = hasWindow && index == 0 });

        return list;
    }
    #endregion
}
