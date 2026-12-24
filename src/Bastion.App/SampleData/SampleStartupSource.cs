using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The fictional PC's startup entries in every place Windows starts programs from,
/// switched on and off in memory.
/// </summary>
public sealed class SampleStartupSource : IStartupSource
{
    #region Fields
    private readonly Lock gate = new Lock();
    private readonly List<StartupEntry> entries =
    [
        Entry(StartupLocation.RegistryCurrentUser, "Contoso Chat", @"C:\Users\alex\AppData\Local\Contoso\Chat\chat.exe", "Contoso Ltd.", true),
        Entry(StartupLocation.RegistryCurrentUser, "Fabrikam Cloud Drive", @"C:\Users\alex\AppData\Local\Fabrikam\Drive\fdrive.exe", "Fabrikam, Inc.", true),
        Entry(StartupLocation.RegistryCurrentUser, "Northwind Music", @"C:\Users\alex\AppData\Roaming\Northwind\Music\nwmusic.exe", "Northwind Traders", true),
        Entry(StartupLocation.RegistryAllUsers, "Fabrikam Audio Console", @"C:\Program Files\Fabrikam\Audio\fabaudio.exe", "Fabrikam, Inc.", true),
        Entry(StartupLocation.RegistryAllUsers, "Contoso Updater", @"C:\Program Files\Contoso\Updater\cupdate.exe", "Contoso Ltd.", false),
        Entry(StartupLocation.StartupFolderCurrentUser, "Litware Notes", @"C:\Users\alex\AppData\Local\Programs\Litware Notes\notes.exe", "Litware, Inc.", true),
        Entry(StartupLocation.ScheduledTask, "Adventure Works Game Launcher", @"C:\Program Files\Adventure Works\Launcher\awlauncher.exe", "Adventure Works Cycles", true) with { Schedule = TaskSchedule.SignIn, Key = @"\Adventure Works\Launcher at sign-in" },
        Entry(StartupLocation.BackgroundTask, "Contoso Photos", @"C:\Program Files\WindowsApps\Contoso.Photos_4.2.0.0_x64\photos.exe", "Contoso Ltd.", true)
    ];
    #endregion

    #region Public Methods
    public bool Reads(StartupLocation location)
    {
        return true;
    }

    public IReadOnlyList<StartupEntry> Read()
    {
        lock (gate)
        {
            return entries.ToList();
        }
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        lock (gate)
        {
            int index = entries.FindIndex(candidate => string.Equals(candidate.Id, entry.Id, StringComparison.Ordinal));

            if (index >= 0)
                entries[index] = entries[index] with { IsEnabled = enabled };
        }
    }
    #endregion

    #region Static Methods
    private static StartupEntry Entry(StartupLocation location, string name, string path, string publisher, bool enabled)
    {
        return new StartupEntry
        {
            Id = StartupEntry.CreateId(location, name),
            Name = name,
            Command = "\"" + path + "\" --background",
            ExecutablePath = path,
            Publisher = publisher,
            Location = location,
            Key = name,
            IsEnabled = enabled,
            NeedsAdministrator = location is StartupLocation.RegistryAllUsers or StartupLocation.ScheduledTask
        };
    }
    #endregion
}
