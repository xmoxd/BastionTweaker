using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Reads every startup entry and turns entries off and on. Nothing is deleted: Run keys
/// and Startup folder items get Task Manager's StartupApproved value and scheduled tasks
/// are disabled or enabled. Every change is journaled and can be undone.
///
/// Flow: find the entry again by its id; when it needs administrator rights and this
/// process has none, or Windows refuses the write, hand the same change to the elevated
/// runner. The app runs as administrator, so it changes everything here and its runner
/// only reports that rights are missing; the command-line agent relaunches itself
/// elevated for that one command (and journals it). Otherwise change it here and journal it.
/// </summary>
public sealed class StartupManager
{
    #region Constants
    public const string AgentCommand = "startup";
    public const string SetAction = "set";
    public const string UndoAction = "undo";
    public const string OnValue = "on";
    public const string OffValue = "off";
    #endregion

    #region Fields
    private readonly List<IStartupSource> sources;
    private readonly IStartupJournal journal;
    private readonly IElevationService elevationService;
    private readonly IElevatedAgentRunner agentRunner;
    private readonly TimeProvider timeProvider;
    #endregion

    public StartupManager(IEnumerable<IStartupSource> sources, IStartupJournal journal, IElevationService elevationService, IElevatedAgentRunner agentRunner, TimeProvider timeProvider)
    {
        this.sources = sources.ToList();
        this.journal = journal;
        this.elevationService = elevationService;
        this.agentRunner = agentRunner;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    /// <summary>
    /// Every entry, grouped as the Startup page shows them and sorted by name.
    /// </summary>
    public IReadOnlyList<StartupEntry> ReadAll()
    {
        return sources
            .SelectMany(source => source.Read())
            .OrderBy(entry => entry.Group)
            .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<StartupChange> ReadChanges()
    {
        return journal.ReadAll();
    }

    public Task<StartupChangeResult> SetEnabledAsync(string entryId, bool enabled, CancellationToken cancellationToken)
    {
        return ChangeAsync(entryId, enabled, null, [AgentCommand, SetAction, entryId, enabled ? OnValue : OffValue], cancellationToken);
    }

    /// <summary>
    /// Sets the entry of a journaled change back to how it was before that change.
    /// </summary>
    public Task<StartupChangeResult> UndoAsync(string changeId, CancellationToken cancellationToken)
    {
        StartupChange? change = journal.ReadAll().FirstOrDefault(entry => string.Equals(entry.Id, changeId, StringComparison.Ordinal));

        if (change == null)
            return Task.FromResult(StartupChangeResult.Failed);

        return ChangeAsync(change.EntryId, change.WasEnabled, change.Id, [AgentCommand, UndoAction, changeId], cancellationToken);
    }
    #endregion

    #region Private Methods
    private async Task<StartupChangeResult> ChangeAsync(string entryId, bool enabled, string? revertsChangeId, string[] agentArguments, CancellationToken cancellationToken)
    {
        StartupEntry? entry = ReadAll().FirstOrDefault(candidate => string.Equals(candidate.Id, entryId, StringComparison.Ordinal));

        if (entry == null)
            return StartupChangeResult.Failed;

        if (entry.IsEnabled == enabled)
            return StartupChangeResult.Unchanged;

        bool isElevated = elevationService.IsProcessElevated();

        if (entry.NeedsAdministrator && !isElevated)
            return await RunElevatedAsync(agentArguments, cancellationToken);

        IStartupSource? source = sources.FirstOrDefault(candidate => candidate.Reads(entry.Location));

        if (source == null)
            return StartupChangeResult.Failed;

        try
        {
            source.SetEnabled(entry, enabled);
        }
        catch (UnauthorizedAccessException) when (!isElevated)
        {
            return await RunElevatedAsync(agentArguments, cancellationToken);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException || exception is IOException || exception is InvalidOperationException)
        {
            return StartupChangeResult.Failed;
        }

        journal.Write(new StartupChange
        {
            Id = Guid.NewGuid().ToString("N"),
            EntryId = entry.Id,
            EntryName = entry.Name,
            Location = entry.Location,
            WasEnabled = entry.IsEnabled,
            IsEnabled = enabled,
            ChangedAt = timeProvider.GetUtcNow(),
            RevertsChangeId = revertsChangeId
        });

        return StartupChangeResult.Changed;
    }

    private async Task<StartupChangeResult> RunElevatedAsync(string[] agentArguments, CancellationToken cancellationToken)
    {
        ElevatedRunResult result = await agentRunner.RunAsync(agentArguments, cancellationToken);

        return result switch
        {
            ElevatedRunResult.Succeeded => StartupChangeResult.Changed,
            ElevatedRunResult.Declined => StartupChangeResult.Declined,
            ElevatedRunResult.Unavailable => StartupChangeResult.NeedsAdministrator,
            _ => StartupChangeResult.Failed
        };
    }
    #endregion
}
