using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The notices at the top of the window, above every page: Bastion closed unexpectedly last
/// time, saved data that could not be read and was started afresh, and parts of Bastion that
/// did not start. Resets and failures can be found at any time, as pages read their files, so
/// both lists are followed for the whole run and shown on the UI thread.
/// </summary>
public sealed class StartupNoticesViewModel
{
    #region Constants
    private const string CrashKey = "crash";
    private const string ResetKey = "reset";
    private const string FeaturePrefix = "feature:";
    #endregion

    #region Static Fields
    private static readonly Dictionary<DataKind, string> dataNames = new Dictionary<DataKind, string>
    {
        [DataKind.Settings] = StringKeys.DataSettings,
        [DataKind.Exclusions] = StringKeys.DataExclusions,
        [DataKind.CleanHistory] = StringKeys.DataCleanHistory,
        [DataKind.CleanPlan] = StringKeys.DataCleanPlan,
        [DataKind.ComponentStoreMeasurement] = StringKeys.DataComponentStore,
        [DataKind.StartupHistory] = StringKeys.DataHistory,
        [DataKind.ServiceHistory] = StringKeys.DataHistory,
        [DataKind.AppHistory] = StringKeys.DataHistory,
        [DataKind.TweakHistory] = StringKeys.DataHistory,
        [DataKind.UnlockHistory] = StringKeys.DataHistory,
        [DataKind.ActivityHistory] = StringKeys.DataHistory,
        [DataKind.TweakState] = StringKeys.DataTweakState,
        [DataKind.PendingDeletes] = StringKeys.DataPendingDeletes,
        [DataKind.AutomaticScanSummary] = StringKeys.DataAutomaticScan,
        [DataKind.HealthSnapshots] = StringKeys.DataHealthSnapshots,
        [DataKind.GameSession] = StringKeys.DataGameSession,
        [DataKind.Subscriptions] = StringKeys.DataSubscriptions,
        [DataKind.Reminders] = StringKeys.DataReminders,
        [DataKind.ShownReminders] = StringKeys.DataReminders,
        [DataKind.PersonalHistory] = StringKeys.DataPersonalHistory,
        [DataKind.NotificationHistory] = StringKeys.DataNotifications,
    };

    private static readonly Dictionary<OptionalFeature, string> featureNames = new Dictionary<OptionalFeature, string>
    {
        [OptionalFeature.GameSessions] = StringKeys.FeatureGameSessions,
        [OptionalFeature.HealthSnapshots] = StringKeys.FeatureHealthSnapshots,
        [OptionalFeature.AutomaticScans] = StringKeys.FeatureAutomaticScans,
        [OptionalFeature.TweakChecks] = StringKeys.FeatureTweakChecks,
    };
    #endregion

    #region Fields
    private readonly IDataResetLog resets;
    private readonly ICrashReports crashes;
    private readonly OptionalFeatureRunner features;
    private readonly ILocalizedStrings strings;
    private readonly ITextClipboard clipboard;
    private readonly IUiDispatcher dispatcher;
    private readonly HashSet<string> dismissed = new HashSet<string>(StringComparer.Ordinal);
    private int resetsShown;
    private bool isStarted;
    #endregion

    #region Properties
    public ObservableCollection<StartupNoticeViewModel> Notices { get; } = [];
    #endregion

    public StartupNoticesViewModel(IDataResetLog resets, ICrashReports crashes, OptionalFeatureRunner features, ILocalizedStrings strings, ITextClipboard clipboard, IUiDispatcher dispatcher)
    {
        this.resets = resets;
        this.crashes = crashes;
        this.features = features;
        this.strings = strings;
        this.clipboard = clipboard;
        this.dispatcher = dispatcher;
    }

    #region Public Methods
    /// <summary>
    /// Shows what is known now and follows what is found later. Call once, on the UI thread.
    /// </summary>
    public void Start()
    {
        if (isStarted)
            return;

        isStarted = true;
        CrashReport? crash = crashes.TakeLast();

        if (crash != null)
            Notices.Add(CreateCrashNotice(crash));

        resets.Changed += OnResetsChanged;
        features.Changed += OnFeaturesChanged;
        ShowResets();
        ShowFeatures();
    }

    /// <summary>
    /// The person closed the notice. A reset notice comes back only for data reset later.
    /// </summary>
    public void Dismiss(StartupNoticeViewModel notice)
    {
        Notices.Remove(notice);

        if (notice.Kind == StartupNoticeKind.DataReset)
            resetsShown = resets.Resets.Count;
        else
            dismissed.Add(notice.Key);
    }
    #endregion

    #region Private Methods
    private StartupNoticeViewModel CreateCrashNotice(CrashReport crash)
    {
        DateTimeOffset local = crash.At.ToLocalTime();
        string date = local.ToString(strings.GetString(StringKeys.FormatLongDate), CultureInfo.CurrentCulture);
        string time = local.ToString("t", CultureInfo.CurrentCulture);
        string message = string.Format(CultureInfo.CurrentCulture, strings.GetString(StringKeys.NoticeCrashText), date, time);
        return new StartupNoticeViewModel(StartupNoticeKind.Crash, CrashKey, strings.GetString(StringKeys.NoticeCrashTitle), message, CrashTextScrubber.Scrub(crash.Details), Copy);
    }

    private void ShowResets()
    {
        IReadOnlyList<DataReset> all = resets.Resets;

        if (all.Count <= resetsShown)
            return;

        // Everything reset since the notice was last closed; the vault's own files are
        // never reset, and say so on the Vault page instead.
        List<DataKind> kinds = all.Skip(resetsShown).Select(reset => reset.Kind).Where(dataNames.ContainsKey).Distinct().ToList();

        if (kinds.Count == 0)
            return;

        List<string> names = kinds.Select(kind => dataNames[kind]).Distinct(StringComparer.Ordinal).Select(strings.GetString).ToList();
        string list = names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + strings.GetString(StringKeys.NoticeAnd) + names[^1];
        string message = string.Format(CultureInfo.CurrentCulture, strings.GetString(StringKeys.NoticeResetText), list);

        if (kinds.Contains(DataKind.TweakState))
            message += " " + strings.GetString(StringKeys.NoticeResetTweaks);

        if (kinds.Contains(DataKind.Exclusions))
            message += " " + strings.GetString(StringKeys.NoticeResetCleaningOff);

        StartupNoticeViewModel? shown = Notices.FirstOrDefault(notice => notice.Kind == StartupNoticeKind.DataReset);

        if (shown != null)
        {
            shown.Message = message;
            return;
        }

        int index = Notices.Count > 0 && Notices[0].Kind == StartupNoticeKind.Crash ? 1 : 0;
        Notices.Insert(index, new StartupNoticeViewModel(StartupNoticeKind.DataReset, ResetKey, strings.GetString(StringKeys.NoticeResetTitle), message, string.Empty, Copy));
    }

    private void ShowFeatures()
    {
        foreach (OptionalFeatureFailure failure in features.Failures)
        {
            string key = FeaturePrefix + failure.Feature;

            if (dismissed.Contains(key) || Notices.Any(notice => string.Equals(notice.Key, key, StringComparison.Ordinal)))
                continue;

            string title = string.Format(CultureInfo.CurrentCulture, strings.GetString(StringKeys.NoticeFeatureTitle), strings.GetString(featureNames[failure.Feature]));
            Notices.Add(new StartupNoticeViewModel(StartupNoticeKind.FeatureFailed, key, title, strings.GetString(StringKeys.NoticeFeatureText), failure.Details, Copy));
        }
    }

    private void Copy(string details)
    {
        clipboard.SetText(CrashTextScrubber.Scrub(details));
    }
    #endregion

    #region Event Handlers
    private void OnResetsChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(ShowResets);
    }

    private void OnFeaturesChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(ShowFeatures);
    }
    #endregion
}
