using Bastion.EndToEnd.Areas;

namespace Bastion.EndToEnd.Running;

/// <summary>
/// Every step of the end-to-end suite, in the order they run. Areas come in the order a
/// person would meet them; History comes after the pages whose changes it lists. Setup
/// installs, upgrades and uninstalls Bastion with the setup program and leaves this build
/// installed for the Settings steps that follow. The
/// personal pages come after Locked files, whose restart step expects no reminders to keep
/// the sign-in task, and run from the installed copy so their reminders reach a real
/// sign-in. Upgrade puts Bastion's own data aside, checks each earlier version's data, and puts it back. Uninstalling Bastion comes last. With --only, the run keeps the listed areas plus the
/// opening safety checks. The short pass over a downloaded release (Published) and the long
/// Startup soak (StartupSoak) run only when they are listed.
/// </summary>
public static class Suite
{
    #region Static Fields
    // Areas that run only when listed: the short pass over a downloaded release, and the
    // two-to-three hour hunt for the Startup crash.
    private static readonly HashSet<string> onlyByName = new HashSet<string>(StringComparer.Ordinal) { PublishedSteps.Area, StartupSoakSteps.Area };
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create(IReadOnlySet<string> areas)
    {
        List<E2EStep> steps = [];
        steps.AddRange(RunSteps.Create());
        steps.AddRange(SampleDataSteps.Create());
        steps.AddRange(HomeSteps.Create());
        steps.AddRange(BackgroundSteps.Create());
        steps.AddRange(CleanSteps.Create());
        steps.AddRange(LargeFileSteps.Create());
        steps.AddRange(StressSteps.Create());
        steps.AddRange(StartupSteps.Create());
        steps.AddRange(ServiceSteps.Create());
        steps.AddRange(AppSteps.Create());
        steps.AddRange(TweakSteps.Create());
        steps.AddRange(GamingSteps.Create());
        steps.AddRange(MemorySteps.Create());
        steps.AddRange(HealthSteps.Create());
        steps.AddRange(SetupSteps.Create());
        steps.AddRange(SettingsSteps.CreateBeforeLockedFiles());
        steps.AddRange(LockedFileSteps.Create());
        steps.AddRange(HistorySteps.Create());
        steps.AddRange(VaultSteps.Create());
        steps.AddRange(SubscriptionSteps.Create());
        steps.AddRange(PersonalSteps.Create());
        steps.AddRange(UpgradeSteps.Create());
        steps.AddRange(StartupSteps.CreateCleanup());
        steps.AddRange(ServiceSteps.CreateCleanup());
        steps.AddRange(SettingsSteps.CreateUninstall());
        steps.AddRange(PublishedSteps.Create());
        steps.AddRange(StartupSoakSteps.Create());

        if (areas.Count == 0)
            return steps.Where(step => !onlyByName.Contains(step.Area)).ToList();

        return steps.Where(step => string.Equals(step.Area, RunSteps.Area, StringComparison.Ordinal) || areas.Contains(step.Area)).ToList();
    }
    #endregion
}
