using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Finds what holds a file or folder and acts on it: asks an app to close, ends a process
/// after the user confirmed, stops a service through the service manager, moves the path to
/// the Recycle Bin, deletes it permanently or queues it for deletion at the next sign-in.
///
/// Looking for holders always ends: the finder has its own time limits, and the whole
/// lookup is given <see cref="LookupLimit"/> on top. A lookup that fails or runs out of time
/// is reported as such, never left waiting.
///
/// Every path rule is judged on the final path Windows resolves, and judged again just
/// before deleting. Every process rule (critical process, antivirus, Bastion) is judged
/// again at the moment of the action, together with a check that the process kept open
/// when it was listed still has the same image path and start time.
/// </summary>
public sealed class UnlockManager
{
    #region Static Fields
    private static readonly TimeSpan closeWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan endWait = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The most a whole lookup may take, path checks included.
    /// </summary>
    public static readonly TimeSpan DefaultLookupLimit = TimeSpan.FromSeconds(10);
    #endregion

    #region Fields
    private readonly IHolderFinder finder;
    private readonly IUnlockFileSystem fileSystem;
    private readonly UnlockPolicy policy;
    private readonly ServiceManager services;
    private readonly IPendingDeleteStore pendingDeletes;
    private readonly IUnlockJournal journal;
    private readonly IInstallLocation installLocation;
    private readonly IAutoScanScheduler scheduler;
    private readonly TimeProvider timeProvider;
    #endregion

    #region Properties
    /// <summary>
    /// The most a whole lookup may take; tests shorten it.
    /// </summary>
    public TimeSpan LookupLimit { get; init; } = DefaultLookupLimit;

    /// <summary>
    /// Deleting at the next restart needs the installed sign-in task: there already, or
    /// created now, which only the installed copy may do.
    /// </summary>
    public bool CanDeleteAtRestart
    {
        get
        {
            return installLocation.IsInstalled() && (scheduler.IsRegistered(AutoScanTrigger.SignIn) || installLocation.IsRunningInstalled());
        }
    }
    #endregion

    public UnlockManager(IHolderFinder finder, IUnlockFileSystem fileSystem, UnlockPolicy policy, ServiceManager services, IPendingDeleteStore pendingDeletes, IUnlockJournal journal, IInstallLocation installLocation, IAutoScanScheduler scheduler, TimeProvider timeProvider)
    {
        this.finder = finder;
        this.fileSystem = fileSystem;
        this.policy = policy;
        this.services = services;
        this.pendingDeletes = pendingDeletes;
        this.journal = journal;
        this.installLocation = installLocation;
        this.scheduler = scheduler;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public async Task<UnlockInspection> InspectAsync(string path, CancellationToken cancellationToken)
    {
        Task<UnlockInspection> lookup = Task.Run(() => LookAsync(path, cancellationToken), cancellationToken);

        try
        {
            return await lookup.WaitAsync(LookupLimit, timeProvider, cancellationToken);
        }
        catch (TimeoutException)
        {
            // The lookup is left to finish on its own; whatever it opened is released then.
            _ = lookup.ContinueWith(late => late.Result.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            return Unchecked(path, HolderSearchStatus.Incomplete);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return Unchecked(path, HolderSearchStatus.Failed);
        }
    }

    /// <summary>
    /// The reason Bastion will not act on this holder, judged now.
    /// </summary>
    public UnlockRefusal? CheckHolder(IHeldProcess holder)
    {
        UnlockRefusal? refusal = policy.CheckProcess(holder);

        if (refusal != null)
            return refusal;

        return holder.IsSameProcess() ? null : new UnlockRefusal(UnlockRefusalReason.ProcessChanged, holder.Name);
    }

    public async Task<UnlockOutcome> CloseAppAsync(IHeldProcess holder, CancellationToken cancellationToken)
    {
        UnlockRefusal? refusal = holder.Kind == HolderKind.Service ? new UnlockRefusal(UnlockRefusalReason.WindowsService, holder.Name) : CheckHolder(holder);

        if (refusal != null)
            return new UnlockOutcome(UnlockActionResult.Refused, refusal, null);

        if (!holder.RequestClose())
            return new UnlockOutcome(UnlockActionResult.Failed, null, null);

        bool exited = await holder.WaitForExitAsync(closeWait, cancellationToken);

        if (!exited)
            return new UnlockOutcome(UnlockActionResult.StillRunning, null, null);

        Journal(UnlockChangeKind.ClosedApp, holder.Name, holder.ImagePath);
        return new UnlockOutcome(UnlockActionResult.Done, null, null);
    }

    /// <summary>
    /// Ends the process at once. The caller has confirmed with the user, naming the app and
    /// warning about unsaved work. Services are never ended.
    /// </summary>
    public async Task<UnlockOutcome> EndProcessAsync(IHeldProcess holder, CancellationToken cancellationToken)
    {
        UnlockRefusal? refusal = holder.Kind == HolderKind.Service ? new UnlockRefusal(UnlockRefusalReason.WindowsService, holder.Name) : CheckHolder(holder);

        if (refusal != null)
            return new UnlockOutcome(UnlockActionResult.Refused, refusal, null);

        try
        {
            holder.Terminate();
        }
        catch (InvalidOperationException exception)
        {
            return new UnlockOutcome(UnlockActionResult.Failed, null, exception.Message);
        }

        await holder.WaitForExitAsync(endWait, cancellationToken);
        Journal(UnlockChangeKind.EndedProcess, holder.Name, holder.ImagePath);
        return new UnlockOutcome(UnlockActionResult.Done, null, null);
    }

    /// <summary>
    /// Stops a service through the service manager, which refuses Windows services and
    /// services a running service needs, and journals the change so History can start it
    /// again.
    /// </summary>
    public async Task<UnlockOutcome> StopServiceAsync(IHeldProcess holder, CancellationToken cancellationToken)
    {
        if (holder.Kind != HolderKind.Service || holder.ServiceName == null)
            return new UnlockOutcome(UnlockActionResult.Failed, null, null);

        UnlockRefusal? refusal = policy.CheckProcess(holder);

        if (refusal != null && refusal.Reason != UnlockRefusalReason.NoAccess)
            return new UnlockOutcome(UnlockActionResult.Refused, refusal, null);

        ServiceChangeOutcome outcome = await services.StopAsync(holder.ServiceName, cancellationToken);

        return outcome.Result switch
        {
            ServiceChangeResult.Changed or ServiceChangeResult.Unchanged => new UnlockOutcome(UnlockActionResult.Done, null, null),
            ServiceChangeResult.WindowsService => new UnlockOutcome(UnlockActionResult.Refused, new UnlockRefusal(UnlockRefusalReason.WindowsService, holder.Name), null),
            ServiceChangeResult.NeededByRunningService => new UnlockOutcome(UnlockActionResult.Refused, null, outcome.Detail),
            _ => new UnlockOutcome(UnlockActionResult.Failed, null, outcome.Detail)
        };
    }

    /// <summary>
    /// Deletes the path with the cleaner's deleter after judging it once more. It can't be undone.
    /// </summary>
    public UnlockOutcome Delete(string path)
    {
        UnlockRefusal? refusal = CheckPathNow(path);

        if (refusal != null)
            return new UnlockOutcome(UnlockActionResult.Refused, refusal, null);

        string? failure = fileSystem.Delete(Path.GetFullPath(path));

        if (failure != null)
            return new UnlockOutcome(UnlockActionResult.Failed, null, failure);

        Journal(UnlockChangeKind.Deleted, Path.GetFullPath(path), null);
        return new UnlockOutcome(UnlockActionResult.Done, null, null);
    }

    /// <summary>
    /// Moves the path to the signed-in user's Recycle Bin after judging it once more. The move
    /// runs with that user's own rights, so a path swapped for a link can't borrow Bastion's
    /// administrator rights; when it can't go to the Recycle Bin nothing is deleted and the
    /// caller may offer a permanent delete instead.
    /// </summary>
    public async Task<UnlockOutcome> MoveToRecycleBinAsync(string path, CancellationToken cancellationToken)
    {
        UnlockRefusal? refusal = CheckPathNow(path);

        if (refusal != null)
            return new UnlockOutcome(UnlockActionResult.Refused, refusal, null);

        string fullPath = Path.GetFullPath(path);
        RecycleResult result = await fileSystem.MoveToRecycleBinAsync(fullPath, cancellationToken);

        switch (result)
        {
            case RecycleResult.Moved:
                Journal(UnlockChangeKind.MovedToRecycleBin, fullPath, null);
                return new UnlockOutcome(UnlockActionResult.Done, null, null);
            case RecycleResult.NoRecycleBin:
                return new UnlockOutcome(UnlockActionResult.NoRecycleBin, null, null);
            case RecycleResult.NoRights:
                return new UnlockOutcome(UnlockActionResult.NoRights, null, null);
            default:
                return new UnlockOutcome(UnlockActionResult.Failed, null, null);
        }
    }

    /// <summary>
    /// Queues the path in Bastion's trusted data folder for the installed sign-in task, and
    /// creates that task when "Scan when I sign in" is off, so the queue is worked through
    /// either way. Not offered when Bastion is not installed.
    /// </summary>
    public UnlockOutcome DeleteAtRestart(string path)
    {
        if (!CanDeleteAtRestart)
            return new UnlockOutcome(UnlockActionResult.Refused, null, null);

        UnlockRefusal? refusal = CheckPathNow(path);

        if (refusal != null)
            return new UnlockOutcome(UnlockActionResult.Refused, refusal, null);

        if (!EnsureSignInTask())
            return new UnlockOutcome(UnlockActionResult.Failed, null, null);

        string fullPath = Path.GetFullPath(path);
        pendingDeletes.Add(new PendingDelete { Id = Guid.NewGuid().ToString("N"), Path = fullPath, RequestedAt = timeProvider.GetUtcNow() });
        Journal(UnlockChangeKind.DeleteScheduled, fullPath, null);
        return new UnlockOutcome(UnlockActionResult.Done, null, null);
    }

    /// <summary>
    /// Run by the installed sign-in task: deletes each queued path with every rule judged
    /// again, and takes it off the queue whatever happens.
    /// </summary>
    public int DeletePending()
    {
        int deleted = 0;

        foreach (PendingDelete pending in pendingDeletes.ReadAll())
        {
            pendingDeletes.Remove(pending.Id);

            if (CheckPathNow(pending.Path) != null)
                continue;

            if (fileSystem.Delete(pending.Path) != null)
                continue;

            Journal(UnlockChangeKind.DeletedAtSignIn, pending.Path, null);
            deleted++;
        }

        return deleted;
    }

    public IReadOnlyList<UnlockChange> ReadChanges()
    {
        return journal.ReadAll();
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// The sign-in task, created from the installed copy when it is missing, but only for an
    /// installed agent that matches this build.
    /// </summary>
    private bool EnsureSignInTask()
    {
        if (scheduler.IsRegistered(AutoScanTrigger.SignIn))
            return true;

        if (installLocation.FindAgentProblem() != null)
            return false;

        try
        {
            scheduler.Register(AutoScanTrigger.SignIn);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task<UnlockInspection> LookAsync(string path, CancellationToken cancellationToken)
    {
        string fullPath = Path.GetFullPath(path);
        string? finalPath = fileSystem.ResolveFinalPath(fullPath);

        if (finalPath == null)
            return new UnlockInspection { Path = fullPath, FinalPath = fullPath, Refusal = new UnlockRefusal(UnlockRefusalReason.NotFound, fullPath) };

        bool isFolder = fileSystem.IsFolder(finalPath);
        UnlockRefusal? refusal = policy.CheckPath(fullPath, finalPath);

        if (refusal != null)
            return new UnlockInspection { Path = fullPath, FinalPath = finalPath, IsFolder = isFolder, Refusal = refusal };

        HolderSearch search = await finder.FindAsync(finalPath, isFolder, cancellationToken);
        return new UnlockInspection { Path = fullPath, FinalPath = finalPath, IsFolder = isFolder, Holders = search.Holders, SearchStatus = search.Status };
    }

    /// <summary>
    /// An inspection whose holders are unknown. Deleting is still offered; every rule is
    /// judged again when the user deletes.
    /// </summary>
    private UnlockInspection Unchecked(string path, HolderSearchStatus status)
    {
        string fullPath;

        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new UnlockInspection { Path = path, FinalPath = path, Refusal = new UnlockRefusal(UnlockRefusalReason.NotFound, path) };
        }

        return new UnlockInspection { Path = fullPath, FinalPath = fullPath, IsFolder = fileSystem.IsFolder(fullPath), SearchStatus = status };
    }

    private UnlockRefusal? CheckPathNow(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string? finalPath = fileSystem.ResolveFinalPath(fullPath);

        if (finalPath == null)
            return new UnlockRefusal(UnlockRefusalReason.NotFound, fullPath);

        return policy.CheckPath(fullPath, finalPath);
    }

    private void Journal(UnlockChangeKind kind, string subject, string? detail)
    {
        journal.Write(new UnlockChange { Id = Guid.NewGuid().ToString("N"), Kind = kind, Subject = subject, Detail = detail, ChangedAt = timeProvider.GetUtcNow() });
    }
    #endregion
}
