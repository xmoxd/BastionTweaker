using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Windows.Startup;

namespace Bastion.Tests.Fixtures;

/// <summary>
/// A test machine for startup entries, built from a JSON fixture: a fake registry with Run
/// values and StartupApproved values, a Startup folder in a temporary folder, sign-in
/// tasks, a journal and a recording elevated agent.
/// </summary>
public sealed class StartupMachine : IDisposable
{
    #region Constants
    private const string RunKind = "Run";
    private const string Run32Kind = "Run32";
    #endregion

    #region Properties
    public StartupFixture Fixture { get; }

    public TemporaryFolder Folder { get; } = new TemporaryFolder();

    public FakeRegistry Registry { get; } = new FakeRegistry();

    public FakeScheduledTaskService Tasks { get; } = new FakeScheduledTaskService();

    public FixedFileDescriber Describer { get; } = new FixedFileDescriber();

    public FixedShortcutReader Shortcuts { get; } = new FixedShortcutReader();

    public RecordingElevatedAgentRunner Agent { get; } = new RecordingElevatedAgentRunner();

    public FixedTimeProvider Time { get; }

    public StartupJournal Journal { get; }

    public StartupFolderPaths StartupFolders { get; }

    public DateTimeOffset Now
    {
        get
        {
            return Fixture.Now;
        }
    }
    #endregion

    public StartupMachine(string fixtureName)
    {
        Fixture = StartupFixtures.Load(fixtureName);
        Time = new FixedTimeProvider(Fixture.Now);
        Journal = new StartupJournal(new FixedAppDataFolder(Folder.CreateFolder("BastionData")), TestResets.SetAside());
        StartupFolders = new StartupFolderPaths(Folder.CreateFolder(Fixture.UserStartupFolder), Folder.CreateFolder(Fixture.AllUsersStartupFolder));

        foreach (FixtureRunValue value in Fixture.RunValues)
        {
            Registry.SetString(value.Root, RunKey(value.Key), value.Name, value.Command);

            if (value.TurnedOffDaysAgo != null)
                Registry.WriteBinary(value.Root, ApprovalKey(value.Key), value.Name, StartupApproval.Create(false, Fixture.Now.AddDays(-value.TurnedOffDaysAgo.Value)));
        }

        foreach (FixtureDescription description in Fixture.Descriptions)
            Describer.Descriptions[Environment.ExpandEnvironmentVariables(description.Path)] = new FileDescription(description.Description, description.Publisher);

        foreach (FixtureStartupItem item in Fixture.UserStartupItems)
        {
            Folder.WriteText(Path.Join(Fixture.UserStartupFolder, item.File), item.Text);

            if (item.Target != null)
                Shortcuts.Targets[item.File] = new ShortcutTarget(item.Target, string.Empty);
        }

        foreach (FixtureTask task in Fixture.Tasks)
            Tasks.Tasks.Add(new ScheduledTaskInfo { Path = task.Path, Name = task.Name, Command = task.Command, Author = task.Author, IsEnabled = task.IsEnabled, NeedsAdministrator = task.NeedsAdministrator });

        Registry.ResetWriteCount();
    }

    #region Public Methods
    public StartupManager CreateManager(bool isElevated)
    {
        List<IStartupSource> sources =
        [
            new RegistryRunSource(Registry, Describer, Time),
            new StartupFolderSource(StartupFolders, Registry, Shortcuts, Describer, Time),
            new ScheduledTaskSource(Tasks, Describer)
        ];

        return new StartupManager(sources, Journal, new FixedElevationService(isElevated), Agent, Time);
    }

    public async Task<StartupViewModel> LoadAsync(bool isElevated)
    {
        StartupViewModel startup = new StartupViewModel(CreateManager(isElevated), new ResourceFileStrings());
        await startup.LoadAsync();
        return startup;
    }

    /// <summary>
    /// The value Task Manager keeps for an item, read from the approval key of its kind:
    /// Run, Run32 or StartupFolder.
    /// </summary>
    public byte[]? ReadApproval(RegistryRoot root, string kind, string name)
    {
        return Registry.ReadBinary(root, ApprovalKey(kind), name);
    }

    public IReadOnlyList<RegistryStringValue> ReadRunValues(RegistryRoot root)
    {
        return Registry.ReadStrings(root, RegistryRunSource.RunKey);
    }
    #endregion

    #region Static Methods
    public static StartupEntryViewModel Row(StartupViewModel startup, string name)
    {
        return startup.Groups.SelectMany(group => group.Entries).Single(row => row.Name == name);
    }

    private static string RunKey(string kind)
    {
        return string.Equals(kind, Run32Kind, StringComparison.Ordinal) ? RegistryRunSource.Run32Key : RegistryRunSource.RunKey;
    }

    private static string ApprovalKey(string kind)
    {
        if (string.Equals(kind, RunKind, StringComparison.Ordinal))
            return StartupApproval.RunKey;

        return string.Equals(kind, Run32Kind, StringComparison.Ordinal) ? StartupApproval.Run32Key : StartupApproval.StartupFolderKey;
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)Folder).Dispose();
    }
    #endregion
}
