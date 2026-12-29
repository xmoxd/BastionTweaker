using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Reads, removes and restores the built-in Windows apps of <see cref="BuiltInAppCatalog"/>.
///
/// Removal is for every account and for new accounts. Each app counts as removed only
/// when Windows no longer has it afterwards; only then is it journaled for History. A
/// removed app that is present again, most often after a Windows feature update, is
/// reported as back. Restore registers the app again from the files Windows kept, or
/// gives the Microsoft Store page when they are gone.
/// </summary>
public sealed class BuiltInAppManager
{
    #region Constants
    private const string IdPrefix = "BuiltIn:";
    private const string StoreProductLink = "ms-windows-store://pdp/?ProductId=";
    private const string StoreFamilyLink = "ms-windows-store://pdp/?PFN=";
    #endregion

    #region Fields
    private readonly IBuiltInPackageSystem packages;
    private readonly IRestorePointCreator restorePoints;
    private readonly IAppJournal journal;
    private readonly TimeProvider timeProvider;
    #endregion

    public BuiltInAppManager(IBuiltInPackageSystem packages, IRestorePointCreator restorePoints, IAppJournal journal, TimeProvider timeProvider)
    {
        this.packages = packages;
        this.restorePoints = restorePoints;
        this.journal = journal;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    /// <summary>
    /// Every offered app that Windows has now or that Bastion removed, in catalog order.
    /// Apps that are neither are left out.
    /// </summary>
    public IReadOnlyList<BuiltInAppState> ReadAll()
    {
        Dictionary<string, BuiltInPackage> present = ReadPresent(BuiltInAppCatalog.Removable.Select(app => app.PackageName));
        Dictionary<string, AppChange> latest = LatestChanges();
        List<BuiltInAppState> states = [];

        foreach (BuiltInAppDefinition definition in BuiltInAppCatalog.Removable)
        {
            present.TryGetValue(definition.PackageName, out BuiltInPackage? package);
            latest.TryGetValue(definition.PackageName, out AppChange? change);
            AppChange? removal = change != null && !change.IsRestore ? change : null;

            if (package == null && removal == null)
                continue;

            BuiltInAppStatus status = package == null ? BuiltInAppStatus.Removed : removal == null ? BuiltInAppStatus.Installed : BuiltInAppStatus.CameBack;
            states.Add(new BuiltInAppState { Definition = definition, Status = status, Package = package, Removal = removal });
        }

        return states;
    }

    /// <summary>
    /// Removes each app in turn, after a restore point when one is asked for. When the
    /// restore point cannot be made nothing is removed.
    /// </summary>
    public async Task<BuiltInRemovalReport> RemoveAsync(IReadOnlyList<string> packageNames, bool createRestorePoint, string restorePointDescription, CancellationToken cancellationToken)
    {
        if (createRestorePoint)
        {
            try
            {
                await restorePoints.CreateAsync(restorePointDescription, cancellationToken);
            }
            catch (InvalidOperationException exception)
            {
                return new BuiltInRemovalReport { RestorePointFailed = true, RestorePointDetail = exception.Message };
            }
        }

        List<BuiltInRemovalOutcome> outcomes = [];

        foreach (string packageName in packageNames)
            outcomes.Add(await RemoveOneAsync(packageName, cancellationToken));

        return new BuiltInRemovalReport { Outcomes = outcomes };
    }

    public async Task<BuiltInRestoreOutcome> RestoreAsync(string packageName, CancellationToken cancellationToken)
    {
        BuiltInAppDefinition? definition = BuiltInAppCatalog.Find(packageName);

        if (definition == null)
            return new BuiltInRestoreOutcome(BuiltInRestoreResult.Failed, null, null);

        LatestChanges().TryGetValue(definition.PackageName, out AppChange? removal);
        string? storeLink = StoreLink(definition, removal);
        string? manifest = packages.FindManifest(removal?.InstallLocation);

        if (manifest == null)
            return new BuiltInRestoreOutcome(BuiltInRestoreResult.FilesGone, storeLink, null);

        try
        {
            await packages.RegisterAsync(manifest, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return new BuiltInRestoreOutcome(BuiltInRestoreResult.Failed, storeLink, exception.Message);
        }

        BuiltInPackage? package = await Task.Run(() => Find(definition.PackageName), cancellationToken);

        if (package == null || !package.IsInstalled)
            return new BuiltInRestoreOutcome(BuiltInRestoreResult.Failed, storeLink, null);

        journal.Write(Change(definition, package, true));
        return new BuiltInRestoreOutcome(BuiltInRestoreResult.Restored, null, null);
    }
    #endregion

    #region Private Methods
    private async Task<BuiltInRemovalOutcome> RemoveOneAsync(string packageName, CancellationToken cancellationToken)
    {
        BuiltInAppDefinition? definition = BuiltInAppCatalog.Find(packageName);

        if (definition == null)
            return new BuiltInRemovalOutcome(packageName, packageName, BuiltInRemovalResult.Failed, null);

        BuiltInPackage? package = await Task.Run(() => Find(definition.PackageName), cancellationToken);

        if (package == null)
            return new BuiltInRemovalOutcome(definition.PackageName, definition.Name, BuiltInRemovalResult.Removed, null);

        try
        {
            await packages.RemoveAsync(package, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return new BuiltInRemovalOutcome(definition.PackageName, definition.Name, BuiltInRemovalResult.Failed, exception.Message);
        }

        if (await Task.Run(() => Find(definition.PackageName), cancellationToken) != null)
            return new BuiltInRemovalOutcome(definition.PackageName, definition.Name, BuiltInRemovalResult.StillPresent, null);

        journal.Write(Change(definition, package, false));
        return new BuiltInRemovalOutcome(definition.PackageName, definition.Name, BuiltInRemovalResult.Removed, null);
    }

    private AppChange Change(BuiltInAppDefinition definition, BuiltInPackage package, bool isRestore)
    {
        return new AppChange
        {
            Id = Guid.NewGuid().ToString("N"),
            AppId = IdPrefix + definition.PackageName,
            Name = definition.Name,
            Publisher = package.Publisher,
            Version = package.Version,
            Kind = AppKind.BuiltIn,
            RemovedAt = timeProvider.GetUtcNow(),
            PackageFamilyName = package.FamilyName,
            InstallLocation = package.InstallLocation,
            IsRestore = isRestore
        };
    }

    private BuiltInPackage? Find(string packageName)
    {
        ReadPresent([packageName]).TryGetValue(packageName, out BuiltInPackage? package);
        return package;
    }

    /// <summary>
    /// The packages Windows has now, by exact package name, never including one Bastion
    /// never removes.
    /// </summary>
    private Dictionary<string, BuiltInPackage> ReadPresent(IEnumerable<string> packageNames)
    {
        HashSet<string> names = packageNames.Where(name => !BuiltInAppCatalog.IsNeverRemoved(name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, BuiltInPackage> present = new Dictionary<string, BuiltInPackage>(StringComparer.OrdinalIgnoreCase);

        foreach (BuiltInPackage package in packages.ReadAll(names))
        {
            if (names.Contains(package.PackageName) && (package.IsInstalled || package.IsProvisioned))
                present[package.PackageName] = package;
        }

        return present;
    }

    /// <summary>
    /// The latest removal or restore of each built-in app, by package name.
    /// </summary>
    private Dictionary<string, AppChange> LatestChanges()
    {
        return journal.ReadAll()
            .Where(change => change.Kind == AppKind.BuiltIn && change.AppId.StartsWith(IdPrefix, StringComparison.Ordinal))
            .GroupBy(change => change.AppId[IdPrefix.Length..], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderBy(change => change.RemovedAt).Last(), StringComparer.OrdinalIgnoreCase);
    }
    #endregion

    #region Static Methods
    private static string? StoreLink(BuiltInAppDefinition definition, AppChange? removal)
    {
        if (definition.StoreId != null)
            return StoreProductLink + definition.StoreId;

        return string.IsNullOrEmpty(removal?.PackageFamilyName) ? null : StoreFamilyLink + removal.PackageFamilyName;
    }
    #endregion
}
