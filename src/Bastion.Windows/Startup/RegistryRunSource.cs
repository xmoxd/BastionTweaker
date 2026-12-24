using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Startup;

/// <summary>
/// The Run keys for this user, for all users and for 32-bit programs of all users. An
/// entry is turned off or on in the matching StartupApproved key, exactly as Task
/// Manager does; the Run value itself is never touched. All-users entries live under
/// HKLM and need administrator rights to change.
/// </summary>
public sealed class RegistryRunSource : IStartupSource
{
    #region Static Fields
    /// <summary>
    /// The Run key, under HKCU for this user and HKLM for all users.
    /// </summary>
    public static readonly string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>
    /// The 32-bit programs' Run key under HKLM.
    /// </summary>
    public static readonly string Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";

    private static readonly RunLocation[] locations =
    [
        new RunLocation(StartupLocation.RegistryCurrentUser, RegistryRoot.CurrentUser, RunKey, StartupApproval.RunKey, false),
        new RunLocation(StartupLocation.RegistryAllUsers, RegistryRoot.LocalMachine, RunKey, StartupApproval.RunKey, true),
        new RunLocation(StartupLocation.RegistryAllUsers32, RegistryRoot.LocalMachine, Run32Key, StartupApproval.Run32Key, true)
    ];
    #endregion

    #region Fields
    private readonly IRegistryAccess registry;
    private readonly IFileDescriber describer;
    private readonly TimeProvider timeProvider;
    #endregion

    public RegistryRunSource(IRegistryAccess registry, IFileDescriber describer, TimeProvider timeProvider)
    {
        this.registry = registry;
        this.describer = describer;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public bool Reads(StartupLocation location)
    {
        return locations.Any(candidate => candidate.Location == location);
    }

    public IReadOnlyList<StartupEntry> Read()
    {
        List<StartupEntry> entries = [];

        foreach (RunLocation location in locations)
        {
            foreach (RegistryStringValue value in registry.ReadStrings(location.Root, location.KeyPath))
            {
                if (string.IsNullOrWhiteSpace(value.Value))
                    continue;

                string? executablePath = StartupCommandLine.GetExecutablePath(value.Value);
                FileDescription? description = executablePath != null ? describer.Describe(executablePath) : null;

                entries.Add(new StartupEntry
                {
                    Id = StartupEntry.CreateId(location.Location, value.Name),
                    Name = string.IsNullOrWhiteSpace(description?.Description) ? value.Name : description.Description,
                    Command = value.Value,
                    ExecutablePath = executablePath,
                    Publisher = description?.CompanyName,
                    Location = location.Location,
                    Key = value.Name,
                    IsEnabled = StartupApproval.IsEnabled(registry.ReadBinary(location.Root, location.ApprovalKey, value.Name)),
                    NeedsAdministrator = location.NeedsAdministrator
                });
            }
        }

        return entries;
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        RunLocation location = locations.First(candidate => candidate.Location == entry.Location);
        registry.WriteBinary(location.Root, location.ApprovalKey, entry.Key, StartupApproval.Create(enabled, timeProvider.GetUtcNow()));
    }
    #endregion

    private sealed record RunLocation(StartupLocation Location, RegistryRoot Root, string KeyPath, string ApprovalKey, bool NeedsAdministrator);
}
