using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Lists, applies and undoes tweaks, all from the catalog's data, and finds tweaks Windows
/// has reset. Tweaks run in this process, which is already elevated.
///
/// Turning a tweak on: read every operation's current value → record them (before any
/// change, so a half-applied tweak can still be undone) → write the applied values, rolling
/// back the ones written if a later one fails → journal the change.
///
/// Turning it off: for each operation, the place to write comes from the catalog, never from
/// the record. The recorded previous value is written back only when it has the operation's
/// type and lies in its allowed range; otherwise the catalog's default is used.
/// </summary>
public sealed class TweakManager
{
    #region Fields
    private readonly ICatalogSource catalogSource;
    private readonly Dictionary<TweakOperationKind, ITweakOperationHandler> handlers;
    private readonly ITweakStateStore stateStore;
    private readonly ITweakJournal journal;
    private readonly IWindowsVersionSource versionSource;
    private readonly IDesktopUser desktopUser;
    private readonly ITweakMeasurements measurements;
    private readonly TimeProvider timeProvider;
    #endregion

    public TweakManager(ICatalogSource catalogSource, IEnumerable<ITweakOperationHandler> handlers, ITweakStateStore stateStore, ITweakJournal journal, IWindowsVersionSource versionSource, IDesktopUser desktopUser, ITweakMeasurements measurements, TimeProvider timeProvider)
    {
        this.catalogSource = catalogSource;
        this.handlers = handlers.ToDictionary(handler => handler.Kind);
        this.stateStore = stateStore;
        this.journal = journal;
        this.versionSource = versionSource;
        this.desktopUser = desktopUser;
        this.measurements = measurements;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    /// <summary>
    /// The tweaks offered on this PC with their state. Tweaks for other Windows builds or
    /// editions, tweaks whose changes cannot apply here and tweaks the safety policy
    /// refuses are left out.
    /// </summary>
    public async Task<IReadOnlyList<TweakStatus>> ReadAllAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<TweakDefinition> offered = await LoadOfferedAsync(cancellationToken);
        return offered.Select(tweak => new TweakStatus(tweak, StateOf(tweak))).Where(status => status.State != TweakState.NotApplicable).ToList();
    }

    /// <summary>
    /// Tweaks Bastion turned on that are no longer in place on the machine.
    /// </summary>
    public async Task<IReadOnlyList<TweakStatus>> FindDriftAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<TweakDefinition> offered = await LoadOfferedAsync(cancellationToken);
        HashSet<string> applied = stateStore.ReadAll().Select(tweak => tweak.TweakId).ToHashSet(StringComparer.Ordinal);

        return offered
            .Where(tweak => applied.Contains(tweak.Id))
            .Select(tweak => new TweakStatus(tweak, StateOf(tweak)))
            .Where(status => status.State == TweakState.Off)
            .ToList();
    }

    public Task<TweakChangeResult> TurnOnAsync(string tweakId, CancellationToken cancellationToken)
    {
        return TurnOnAsync(tweakId, null, cancellationToken);
    }

    public Task<TweakChangeResult> TurnOffAsync(string tweakId, CancellationToken cancellationToken)
    {
        return TurnOffAsync(tweakId, null, cancellationToken);
    }

    /// <summary>
    /// Puts back every tweak Windows reset, keeping the values recorded the first time.
    /// </summary>
    public async Task<int> ApplyAgainAsync(CancellationToken cancellationToken)
    {
        int applied = 0;

        foreach (TweakStatus drifted in await FindDriftAsync(cancellationToken))
        {
            if (await TurnOnAsync(drifted.Definition.Id, null, cancellationToken) == TweakChangeResult.Changed)
                applied++;
        }

        return applied;
    }

    /// <summary>
    /// Reverses a journaled change: a tweak turned on is turned off, and the other way round.
    /// </summary>
    public Task<TweakChangeResult> UndoAsync(string changeId, CancellationToken cancellationToken)
    {
        TweakChange? change = journal.ReadAll().FirstOrDefault(entry => string.Equals(entry.Id, changeId, StringComparison.Ordinal));

        if (change == null)
            return Task.FromResult(TweakChangeResult.Failed);

        return change.TurnedOn ? TurnOffAsync(change.TweakId, change.Id, cancellationToken) : TurnOnAsync(change.TweakId, change.Id, cancellationToken);
    }

    public IReadOnlyList<TweakChange> ReadChanges()
    {
        return journal.ReadAll();
    }

    /// <summary>
    /// The name key of every tweak in the catalog, offered here or not, so History can
    /// name a change made on another Windows build.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> ReadNameKeysAsync(CancellationToken cancellationToken)
    {
        TweakCatalog catalog = await catalogSource.LoadAsync(cancellationToken);
        return catalog.Tweaks.ToDictionary(tweak => tweak.Id, tweak => tweak.NameKey, StringComparer.Ordinal);
    }

    /// <summary>
    /// The offered tweak with this identifier, or null.
    /// </summary>
    public async Task<TweakDefinition?> FindAsync(string tweakId, CancellationToken cancellationToken)
    {
        IReadOnlyList<TweakDefinition> offered = await LoadOfferedAsync(cancellationToken);
        return offered.FirstOrDefault(tweak => string.Equals(tweak.Id, tweakId, StringComparison.Ordinal));
    }
    #endregion

    #region Private Methods
    private async Task<IReadOnlyList<TweakDefinition>> LoadOfferedAsync(CancellationToken cancellationToken)
    {
        TweakCatalog catalog = await catalogSource.LoadAsync(cancellationToken);
        WindowsVersion version = versionSource.Read();
        return catalog.Tweaks.Where(tweak => AppliesTo(tweak.AppliesTo, version) && TweakSafetyPolicy.IsOffered(tweak) && tweak.Operations.All(operation => handlers.ContainsKey(operation.Kind))).ToList();
    }

    private TweakState StateOf(TweakDefinition tweak)
    {
        if (NeedsDesktopUser(tweak) && desktopUser.Find() == null)
            return TweakState.NotApplicable;

        try
        {
            if (!tweak.Operations.All(operation => handlers[operation.Kind].IsApplicable(operation)))
                return TweakState.NotApplicable;

            return tweak.Operations.All(operation => TweakValueRules.MatchesApplied(operation, handlers[operation.Kind].Read(operation))) ? TweakState.On : TweakState.Off;
        }
        catch (Exception exception) when (IsChangeFailure(exception))
        {
            return TweakState.NotApplicable;
        }
    }

    private async Task<TweakChangeResult> TurnOnAsync(string tweakId, string? revertsChangeId, CancellationToken cancellationToken)
    {
        TweakDefinition? tweak = await FindAsync(tweakId, cancellationToken);

        if (tweak == null)
            return TweakChangeResult.NotOffered;

        if (NeedsDesktopUser(tweak) && desktopUser.Find() == null)
            return TweakChangeResult.NoDesktopUser;

        TweakState state = StateOf(tweak);

        if (state == TweakState.NotApplicable)
            return TweakChangeResult.NotOffered;

        if (state == TweakState.On)
            return TweakChangeResult.Unchanged;

        List<TweakValue> appliedValues = [];

        foreach (TweakOperation operation in tweak.Operations)
        {
            TweakValue? applied = TweakValueRules.ResolveApplied(operation, measurements);

            if (applied == null)
                return TweakChangeResult.Failed;

            appliedValues.Add(applied);
        }

        List<TweakValue?> current = tweak.Operations.Select(operation => handlers[operation.Kind].Read(operation)).ToList();
        AppliedTweak? existing = stateStore.ReadAll().FirstOrDefault(record => string.Equals(record.TweakId, tweak.Id, StringComparison.Ordinal));

        // Applying again after Windows reset a tweak keeps the values found the first time.
        if (existing == null)
            stateStore.Save(new AppliedTweak { TweakId = tweak.Id, AppliedAt = timeProvider.GetUtcNow(), Previous = current.Select((value, index) => TweakValueRules.ToPrevious(index, value)).ToList() });

        int written = 0;

        try
        {
            for (; written < tweak.Operations.Count; written++)
            {
                TweakOperation operation = tweak.Operations[written];
                handlers[operation.Kind].Write(operation, appliedValues[written]);
            }
        }
        catch (Exception exception) when (IsChangeFailure(exception))
        {
            RollBack(tweak, current, written);

            if (existing == null)
                stateStore.Remove(tweak.Id);

            return TweakChangeResult.Failed;
        }

        Journal(tweak.Id, true, revertsChangeId);
        return TweakChangeResult.Changed;
    }

    private async Task<TweakChangeResult> TurnOffAsync(string tweakId, string? revertsChangeId, CancellationToken cancellationToken)
    {
        TweakDefinition? tweak = await FindAsync(tweakId, cancellationToken);

        if (tweak == null)
            return TweakChangeResult.NotOffered;

        if (NeedsDesktopUser(tweak) && desktopUser.Find() == null)
            return TweakChangeResult.NoDesktopUser;

        AppliedTweak? record = stateStore.ReadAll().FirstOrDefault(entry => string.Equals(entry.TweakId, tweak.Id, StringComparison.Ordinal));
        TweakState state = StateOf(tweak);

        if (state == TweakState.NotApplicable)
            return TweakChangeResult.NotOffered;

        if (state == TweakState.Off && record == null)
            return TweakChangeResult.Unchanged;

        try
        {
            for (int index = 0; index < tweak.Operations.Count; index++)
            {
                TweakOperation operation = tweak.Operations[index];
                handlers[operation.Kind].Write(operation, RestoreValue(operation, index, tweak.Operations.Count, record));
            }
        }
        catch (Exception exception) when (IsChangeFailure(exception))
        {
            return TweakChangeResult.Failed;
        }

        stateStore.Remove(tweak.Id);
        Journal(tweak.Id, false, revertsChangeId);
        return TweakChangeResult.Changed;
    }

    private void RollBack(TweakDefinition tweak, List<TweakValue?> previous, int written)
    {
        for (int index = written - 1; index >= 0; index--)
        {
            TweakOperation operation = tweak.Operations[index];

            try
            {
                handlers[operation.Kind].Write(operation, previous[index] ?? TweakValueRules.DefaultOf(operation));
            }
            catch (Exception exception) when (IsChangeFailure(exception))
            {
                // The rest is still rolled back; the record stays, so undo can try again.
            }
        }
    }

    private void Journal(string tweakId, bool turnedOn, string? revertsChangeId)
    {
        journal.Write(new TweakChange { Id = Guid.NewGuid().ToString("N"), TweakId = tweakId, TurnedOn = turnedOn, ChangedAt = timeProvider.GetUtcNow(), RevertsChangeId = revertsChangeId });
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The recorded previous value when it passes the operation's checks, else the default.
    /// A record whose operations do not line up with the catalog is not used at all.
    /// </summary>
    public static TweakValue? RestoreValue(TweakOperation operation, int index, int operationCount, AppliedTweak? record)
    {
        if (record == null || record.Previous.Count != operationCount || record.Previous.Select(value => value.Index).Distinct().Count() != operationCount)
            return TweakValueRules.DefaultOf(operation);

        TweakPreviousValue? previous = record.Previous.FirstOrDefault(value => value.Index == index);

        if (previous == null || !TweakValueRules.IsAllowedPrevious(operation, previous))
            return TweakValueRules.DefaultOf(operation);

        return previous.Missing ? null : TweakValueRules.ToValue(previous);
    }

    public static bool AppliesTo(TweakApplicability applicability, WindowsVersion version)
    {
        if (applicability.MinimumBuild != null && version.Build < applicability.MinimumBuild)
            return false;

        if (applicability.MaximumBuild != null && version.Build > applicability.MaximumBuild)
            return false;

        return applicability.Editions.Count == 0 || applicability.Editions.Contains(version.Edition, StringComparer.OrdinalIgnoreCase);
    }

    private static bool NeedsDesktopUser(TweakDefinition tweak)
    {
        return tweak.Operations.Any(operation => operation.Kind == TweakOperationKind.RegistryValue && operation.Root == RegistryRoot.CurrentUser);
    }

    private static bool IsChangeFailure(Exception exception)
    {
        return exception is UnauthorizedAccessException || exception is IOException || exception is InvalidOperationException || exception is FormatException || exception is ArgumentException;
    }
    #endregion
}
