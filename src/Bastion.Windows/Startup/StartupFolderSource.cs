using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Startup;

/// <summary>
/// Shortcuts and programs in this user's and the all-users Startup folders. Like Task
/// Manager, an item is turned off or on in StartupApproved\StartupFolder, under HKCU for
/// this user's folder and HKLM for the all-users one; the file itself stays.
/// </summary>
public sealed class StartupFolderSource : IStartupSource
{
    #region Constants
    private const string ShortcutExtension = ".lnk";
    private const string DesktopIniName = "desktop.ini";
    #endregion

    #region Fields
    private readonly StartupFolderPaths paths;
    private readonly IRegistryAccess registry;
    private readonly IShortcutReader shortcuts;
    private readonly IFileDescriber describer;
    private readonly TimeProvider timeProvider;
    #endregion

    public StartupFolderSource(StartupFolderPaths paths, IRegistryAccess registry, IShortcutReader shortcuts, IFileDescriber describer, TimeProvider timeProvider)
    {
        this.paths = paths;
        this.registry = registry;
        this.shortcuts = shortcuts;
        this.describer = describer;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public bool Reads(StartupLocation location)
    {
        return location == StartupLocation.StartupFolderCurrentUser || location == StartupLocation.StartupFolderAllUsers;
    }

    public IReadOnlyList<StartupEntry> Read()
    {
        List<StartupEntry> entries = [];
        AddEntries(entries, paths.CurrentUser, StartupLocation.StartupFolderCurrentUser);
        AddEntries(entries, paths.AllUsers, StartupLocation.StartupFolderAllUsers);
        return entries;
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        registry.WriteBinary(GetRoot(entry.Location), StartupApproval.StartupFolderKey, entry.Key, StartupApproval.Create(enabled, timeProvider.GetUtcNow()));
    }
    #endregion

    #region Private Methods
    private void AddEntries(List<StartupEntry> entries, string folder, StartupLocation location)
    {
        if (!Directory.Exists(folder))
            return;

        RegistryRoot root = GetRoot(location);

        foreach (string file in Directory.EnumerateFiles(folder))
        {
            string fileName = Path.GetFileName(file);

            if (string.Equals(fileName, DesktopIniName, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isShortcut = string.Equals(Path.GetExtension(file), ShortcutExtension, StringComparison.OrdinalIgnoreCase);
            ShortcutTarget? target = isShortcut ? shortcuts.Read(file) : new ShortcutTarget(file, string.Empty);
            FileDescription? description = target != null ? describer.Describe(target.Path) : null;

            entries.Add(new StartupEntry
            {
                Id = StartupEntry.CreateId(location, fileName),
                Name = Path.GetFileNameWithoutExtension(file),
                Command = target?.CommandLine ?? file,
                ExecutablePath = target?.Path ?? file,
                Publisher = description?.CompanyName,
                Location = location,
                Key = fileName,
                IsEnabled = StartupApproval.IsEnabled(registry.ReadBinary(root, StartupApproval.StartupFolderKey, fileName)),
                NeedsAdministrator = location == StartupLocation.StartupFolderAllUsers
            });
        }
    }
    #endregion

    #region Static Methods
    private static RegistryRoot GetRoot(StartupLocation location)
    {
        return location == StartupLocation.StartupFolderAllUsers ? RegistryRoot.LocalMachine : RegistryRoot.CurrentUser;
    }
    #endregion
}
