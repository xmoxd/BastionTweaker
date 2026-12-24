using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Counts the Home page's suggestions with the same recommendations the Services, Apps
/// and Startup pages show.
///
/// A service counts when it is third-party, marked Safe to turn off and not already Off.
/// An app counts when it is suggested for removal because it has not been used for 90
/// days. A startup app counts when it starts at sign-in, is turned on, is not from
/// Microsoft and is not one the catalog says to keep.
/// </summary>
public sealed class SuggestionCounter : ISuggestionSource
{
    #region Constants
    private const string MicrosoftPublisher = "Microsoft";
    #endregion

    #region Fields
    private readonly ServiceManager services;
    private readonly AppManager apps;
    private readonly StartupManager startup;
    private readonly RecommendationEngine engine;
    #endregion

    public SuggestionCounter(ServiceManager services, AppManager apps, StartupManager startup, RecommendationEngine engine)
    {
        this.services = services;
        this.apps = apps;
        this.startup = startup;
        this.engine = engine;
    }

    #region Public Methods
    public SuggestionCounts Read()
    {
        return new SuggestionCounts(CountServices(), CountApps(), CountStartup());
    }
    #endregion

    #region Private Methods
    private int CountServices()
    {
        IReadOnlyList<ServiceInfo> all = services.ReadAll();

        return all.Count(service => !service.IsWindowsService && service.StartType != ServiceStartType.Disabled && engine.ForService(service, all).Recommendation == Recommendation.SafeToTurnOff);
    }

    private int CountApps()
    {
        return apps.ReadAll().Count(app => engine.ForApp(app).Reason == RecommendationReason.NotUsedRecently);
    }

    private int CountStartup()
    {
        return startup.ReadAll().Count(CanWait);
    }

    private bool CanWait(StartupEntry entry)
    {
        if (!entry.IsEnabled || entry.Group == StartupGroup.BackgroundTask)
            return false;

        if (entry.Publisher != null && entry.Publisher.StartsWith(MicrosoftPublisher, StringComparison.OrdinalIgnoreCase))
            return false;

        InstalledApp standIn = new InstalledApp { Id = entry.Id, Name = entry.Name, Publisher = entry.Publisher };
        return engine.ForApp(standIn).Recommendation != Recommendation.Keep;
    }
    #endregion
}
