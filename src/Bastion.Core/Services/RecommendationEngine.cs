using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Decides the badge and reason for each service and app from what the catalog knows and
/// what this PC shows.
///
/// Services: a Windows service is always left alone. Otherwise the catalog entry decides,
/// unless the hardware it is made for is absent (safe to turn off) or it would be safe to
/// turn off but a running service depends on it (start when needed). Nothing known is
/// your choice.
///
/// Apps: Keep entries stay Keep. An app the catalog suggests removing is suggested when
/// its hardware is absent or its programs have not run for 90 days; when it ran recently,
/// or when that cannot be told, it is your choice. Nothing known is your choice.
/// </summary>
public sealed class RecommendationEngine
{
    #region Constants
    private const char Wildcard = '*';
    #endregion

    #region Static Fields
    private static readonly TimeSpan unusedAfter = TimeSpan.FromDays(90);
    #endregion

    #region Fields
    private readonly Lazy<IReadOnlyList<CatalogRecommendation>> recommendations;
    private readonly Lazy<IReadOnlyList<HardwareDevice>> devices;
    private readonly TimeProvider timeProvider;
    #endregion

    public RecommendationEngine(ICatalogSource catalogSource, IHardwareInventory hardwareInventory, TimeProvider timeProvider)
    {
        recommendations = new Lazy<IReadOnlyList<CatalogRecommendation>>(() => catalogSource.LoadAsync(CancellationToken.None).GetAwaiter().GetResult().Recommendations);
        devices = new Lazy<IReadOnlyList<HardwareDevice>>(hardwareInventory.GetDevices);
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public RecommendationResult ForService(ServiceInfo service, IReadOnlyList<ServiceInfo> allServices)
    {
        if (service.IsWindowsService)
            return new RecommendationResult(Recommendation.Keep, RecommendationReason.WindowsComponent, null);

        CatalogRecommendation? entry = FindService(service);

        if (entry == null)
            return new RecommendationResult(Recommendation.YourChoice, RecommendationReason.NoInformation, null);

        if (entry.Recommendation != Recommendation.Keep && entry.Hardware != null && !IsPresent(entry.Hardware))
            return new RecommendationResult(Recommendation.SafeToTurnOff, RecommendationReason.HardwareAbsent, entry.Hardware.Description);

        if (entry.Recommendation == Recommendation.SafeToTurnOff)
        {
            ServiceInfo? dependent = FindRunningDependent(service, allServices);

            if (dependent != null)
                return new RecommendationResult(Recommendation.StartWhenNeeded, RecommendationReason.NeededByRunningService, dependent.DisplayName);
        }

        return new RecommendationResult(entry.Recommendation, RecommendationReason.Catalog, entry.Reason);
    }

    public RecommendationResult ForApp(InstalledApp app)
    {
        CatalogRecommendation? entry = FindApp(app);

        if (entry == null)
            return new RecommendationResult(Recommendation.YourChoice, RecommendationReason.NoInformation, null);

        if (entry.Recommendation != Recommendation.SuggestedToRemove)
            return new RecommendationResult(entry.Recommendation, RecommendationReason.Catalog, entry.Reason);

        if (entry.Hardware != null && !IsPresent(entry.Hardware))
            return new RecommendationResult(Recommendation.SuggestedToRemove, RecommendationReason.HardwareAbsent, entry.Hardware.Description);

        if (app.LastUsed == null)
            return new RecommendationResult(Recommendation.YourChoice, RecommendationReason.NoUsageInformation, null);

        if (timeProvider.GetUtcNow() - app.LastUsed.Value >= unusedAfter)
            return new RecommendationResult(Recommendation.SuggestedToRemove, RecommendationReason.NotUsedRecently, null);

        return new RecommendationResult(Recommendation.YourChoice, RecommendationReason.UsedRecently, null);
    }

    /// <summary>
    /// The heading of the group the service belongs to, or null.
    /// </summary>
    public string? GroupOf(ServiceInfo service)
    {
        if (service.IsWindowsService)
            return null;

        return FindService(service)?.Group;
    }
    #endregion

    #region Private Methods
    private CatalogRecommendation? FindService(ServiceInfo service)
    {
        List<CatalogRecommendation> forServices = recommendations.Value.Where(entry => entry.AppliesTo == CatalogTarget.Service).ToList();

        return forServices.FirstOrDefault(entry => entry.ServiceNames.Any(pattern => MatchesServiceName(pattern, service.Name)))
            ?? forServices.FirstOrDefault(entry => MatchesPublisher(entry, service.Publisher));
    }

    private CatalogRecommendation? FindApp(InstalledApp app)
    {
        List<CatalogRecommendation> forApps = recommendations.Value.Where(entry => entry.AppliesTo == CatalogTarget.App).ToList();

        return forApps.FirstOrDefault(entry => entry.AppNames.Any(name => app.Name.Contains(name, StringComparison.OrdinalIgnoreCase)))
            ?? forApps.FirstOrDefault(entry => MatchesPublisher(entry, app.Publisher));
    }

    private bool IsPresent(HardwareRequirement requirement)
    {
        return devices.Value.Any(device => device.Kind == requirement.Kind && requirement.Names.Any(name => device.Name.Contains(name, StringComparison.OrdinalIgnoreCase)));
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// A running service that needs this one, or null.
    /// </summary>
    public static ServiceInfo? FindRunningDependent(ServiceInfo service, IReadOnlyList<ServiceInfo> allServices)
    {
        return allServices.FirstOrDefault(candidate => candidate.State != ServiceState.Stopped && service.Dependents.Contains(candidate.Name, StringComparer.OrdinalIgnoreCase));
    }

    private static bool MatchesServiceName(string pattern, string serviceName)
    {
        if (pattern.EndsWith(Wildcard))
            return serviceName.StartsWith(pattern.TrimEnd(Wildcard), StringComparison.OrdinalIgnoreCase);

        return string.Equals(pattern, serviceName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesPublisher(CatalogRecommendation entry, string? publisher)
    {
        if (string.IsNullOrWhiteSpace(publisher))
            return false;

        return entry.Publishers.Any(candidate => publisher.Contains(candidate, StringComparison.OrdinalIgnoreCase));
    }
    #endregion
}
