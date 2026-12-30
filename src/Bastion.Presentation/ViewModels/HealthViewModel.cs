using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Health page: the five measures from the latest snapshot, each with how it changed
/// since the first snapshot and a small trend, the before-and-after table and the newest
/// snapshots with the change each one followed. The page reads again whenever a snapshot
/// is kept or its idle memory is filled in.
/// </summary>
public sealed partial class HealthViewModel : ObservableObject
{
    #region Constants
    private const int MaximumRows = 8;
    private const double BytesPerGigabyte = 1L << 30;
    private const string GigabyteFormat = "#,0.#";
    private const string StartupGlyph = "\uE7E8";
    private const string ProcessesGlyph = "\uE9F5";
    private const string MemoryGlyph = "\uE964";
    private const string AppsGlyph = "\uE7B5";
    private const string SpaceGlyph = "\uEDA2";
    private const string DefaultSystemDrive = "C:";
    private const double HighMemoryPercent = 85;
    #endregion

    #region Fields
    private readonly HealthRecorder recorder;
    private readonly TweakManager tweaks;
    private readonly DisplayFormatter formatter;
    private readonly TimeProvider timeProvider;
    private readonly SynchronizationContext? context;
    private IReadOnlyDictionary<string, string>? tweakNameKeys;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial bool HasRead { get; set; }

    [ObservableProperty]
    public partial bool LoadFailed { get; set; }

    [ObservableProperty]
    public partial string IntroText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial HealthTile? StartupTile { get; set; }

    [ObservableProperty]
    public partial HealthTile? ProcessesTile { get; set; }

    [ObservableProperty]
    public partial HealthTile? MemoryTile { get; set; }

    [ObservableProperty]
    public partial HealthTile? AppsTile { get; set; }

    [ObservableProperty]
    public partial HealthTile? SpaceTile { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoComparison))]
    public partial bool HasComparison { get; set; }

    [ObservableProperty]
    public partial string ComparisonIntro { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FirstHeader { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LatestHeader { get; set; } = string.Empty;

    /// <summary>
    /// Home's memory tile: the memory in use when idle, its share of the PC's memory and
    /// whether that share is high.
    /// </summary>
    [ObservableProperty]
    public partial string MemoryValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double MemoryPercent { get; set; }

    [ObservableProperty]
    public partial string MemoryFoot { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMemoryNormal))]
    public partial bool IsMemoryHigh { get; set; }

    /// <summary>
    /// Home's startup tile: how many startup apps were turned on at the latest snapshot.
    /// </summary>
    [ObservableProperty]
    public partial string StartupAppsValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SinceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SnapshotsText { get; set; } = string.Empty;

    /// <summary>
    /// The measure Home's trend chart shows: free space, memory, processes, startup apps or
    /// start-up time, in that order.
    /// </summary>
    [ObservableProperty]
    public partial int TrendIndex { get; set; }

    [ObservableProperty]
    public partial HealthTile? SelectedTrend { get; set; }
    #endregion

    #region Properties
    public bool IsShown
    {
        get
        {
            return HasRead && !IsLoading;
        }
    }

    public bool IsMemoryNormal
    {
        get
        {
            return !IsMemoryHigh;
        }
    }

    public bool HasNoComparison
    {
        get
        {
            return !HasComparison;
        }
    }

    public ObservableCollection<HealthComparisonRow> Comparisons { get; } = [];

    public ObservableCollection<HealthSnapshotRow> Snapshots { get; } = [];
    #endregion

    public HealthViewModel(HealthRecorder recorder, HealthSnapshotScheduler scheduler, TweakManager tweaks, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.recorder = recorder;
        this.tweaks = tweaks;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
        context = SynchronizationContext.Current;
        scheduler.SnapshotsChanged += OnSnapshotsChanged;
    }

    #region Public Methods
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsLoading = !HasRead;
        try
        {
            IReadOnlyList<HealthSnapshot> snapshots = await Task.Run(recorder.ReadAll, cancellationToken);
            tweakNameKeys ??= await ReadTweakNamesAsync(cancellationToken);
            Show(snapshots);
            LoadFailed = false;
            HasRead = true;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            LoadFailed = true;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Shows these snapshots, oldest first.
    /// </summary>
    public void Show(IReadOnlyList<HealthSnapshot> snapshots)
    {
        List<HealthSnapshot> ordered = snapshots.OrderBy(s => s.TakenAt).ToList();
        HealthSnapshot? first = ordered.FirstOrDefault();
        HealthSnapshot? latest = ordered.LastOrDefault();
        IntroText = DescribeIntro(ordered);

        StartupTile = BuildTile(ordered, HealthMeasure.StartupTime);
        ProcessesTile = BuildTile(ordered, HealthMeasure.RunningProcesses);
        MemoryTile = BuildTile(ordered, HealthMeasure.IdleMemory);
        AppsTile = BuildTile(ordered, HealthMeasure.StartupApps);
        SpaceTile = BuildTile(ordered, HealthMeasure.FreeSpace);

        Comparisons.Clear();
        foreach (HealthComparison comparison in HealthTrends.BeforeAndAfter(ordered))
            Comparisons.Add(new HealthComparisonRow(TitleOf(comparison.Measure, latest), FormatPlain(comparison.Measure, comparison.First), FormatPlain(comparison.Measure, comparison.Latest), DescribeChange(comparison.Measure, comparison.First, comparison.Latest), IsImproved(comparison.Measure, comparison.First, comparison.Latest)));

        HasComparison = Comparisons.Count > 0 && first != null && latest != null;
        if (first != null && latest != null)
        {
            FirstHeader = formatter.FormatLongDate(first.TakenAt);
            bool isToday = IsToday(latest.TakenAt);
            LatestHeader = isToday ? formatter.GetString(StringKeys.HealthToday) : formatter.FormatLongDate(latest.TakenAt);
            string firstDate = FormatDate(first.TakenAt, StringKeys.HealthDayMonthYear);
            ComparisonIntro = isToday ? formatter.Format(StringKeys.HealthComparisonIntroToday, firstDate) : formatter.Format(StringKeys.HealthComparisonIntroDate, firstDate, FormatDate(latest.TakenAt, StringKeys.HealthDayMonthYear));
        }

        Snapshots.Clear();
        foreach (HealthSnapshot snapshot in Enumerable.Reverse(ordered).Take(MaximumRows))
            Snapshots.Add(new HealthSnapshotRow(DescribeRowTime(snapshot.TakenAt), DescribeCause(snapshot)));

        ShowDashboard(ordered, first, latest);
    }
    #endregion

    #region Private Methods
    private async Task<IReadOnlyDictionary<string, string>?> ReadTweakNamesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await tweaks.ReadNameKeysAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException || exception is InvalidOperationException || exception is System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private string DescribeIntro(List<HealthSnapshot> ordered)
    {
        if (ordered.Count == 0)
            return formatter.GetString(StringKeys.HealthIntroNone);
        if (ordered.Count == 1)
            return formatter.Format(StringKeys.HealthIntroFirst, DescribeWhen(ordered[0].TakenAt));

        HealthSnapshot latest = ordered[ordered.Count - 1];
        return formatter.Format(StringKeys.HealthIntro, DescribeWhen(latest.TakenAt), formatter.GetString(AfterKeyOf(latest.Trigger)));
    }

    private HealthTile BuildTile(List<HealthSnapshot> ordered, HealthMeasure measure)
    {
        IReadOnlyList<HealthTrendPoint> series = HealthTrends.Series(ordered, measure);
        HealthSnapshot? latest = ordered.Count == 0 ? null : ordered[ordered.Count - 1];
        string title = TitleOf(measure, latest);
        string footer = FooterOf(measure, latest);
        string glyph = GlyphOf(measure);
        HealthTrendPoint? latestPoint = HealthTrends.Latest(ordered, measure);
        if (latestPoint == null)
            return new HealthTile(measure, glyph, title, MissingValueOf(measure), MissingNoteOf(measure), false, [], footer);

        string value = FormatValue(measure, latestPoint.Value, latest);
        if (series.Count < 2)
        {
            bool isFirstSnapshot = ordered.Count > 0 && latestPoint.TakenAt == ordered[0].TakenAt;
            string note = formatter.Format(isFirstSnapshot ? StringKeys.HealthFirstPoint : StringKeys.HealthOnePoint, DescribeWhen(latestPoint.TakenAt));
            return new HealthTile(measure, glyph, title, value, note, false, [], footer);
        }

        double firstValue = HealthTrends.BeforeAndAfter(ordered).First(c => c.Measure == measure).First;
        string change = DescribeChange(measure, firstValue, latestPoint.Value);
        bool isSame = string.Equals(change, formatter.GetString(StringKeys.HealthNoChange), StringComparison.Ordinal);
        string changeNote = isSame ? formatter.GetString(StringKeys.HealthSameAsFirst) : formatter.Format(StringKeys.HealthThanFirst, change);
        return new HealthTile(measure, glyph, title, value, changeNote, !isSame && IsImproved(measure, firstValue, latestPoint.Value), series.Select(p => p.Value).ToList(), footer);
    }

    private string TitleOf(HealthMeasure measure, HealthSnapshot? latest)
    {
        switch (measure)
        {
            case HealthMeasure.StartupTime:
                return formatter.GetString(StringKeys.HealthStartupTitle);
            case HealthMeasure.RunningProcesses:
                return formatter.GetString(StringKeys.HealthProcessesTitle);
            case HealthMeasure.IdleMemory:
                return formatter.GetString(StringKeys.HealthMemoryTitle);
            case HealthMeasure.StartupApps:
                return formatter.GetString(StringKeys.HealthAppsTitle);
            default:
                string drive = latest?.SystemDrive?.TrimEnd('\\') ?? DefaultSystemDrive;
                return formatter.Format(StringKeys.HealthSpaceTitle, drive);
        }
    }

    private string FooterOf(HealthMeasure measure, HealthSnapshot? latest)
    {
        switch (measure)
        {
            case HealthMeasure.StartupTime:
                return formatter.GetString(StringKeys.HealthStartupFooter);
            case HealthMeasure.RunningProcesses:
                return formatter.GetString(StringKeys.HealthProcessesFooter);
            case HealthMeasure.IdleMemory:
                return formatter.GetString(StringKeys.HealthMemoryFooter);
            case HealthMeasure.StartupApps:
                return formatter.GetString(StringKeys.HealthAppsFooter);
            default:
                if (latest?.TotalSpaceBytes == null)
                    return string.Empty;
                return formatter.Format(StringKeys.HealthSpaceFooter, formatter.FormatWholeSize(latest.TotalSpaceBytes.Value));
        }
    }

    private string MissingValueOf(HealthMeasure measure)
    {
        if (measure == HealthMeasure.StartupTime)
            return formatter.GetString(StringKeys.HealthStartupMissing);
        if (measure == HealthMeasure.IdleMemory)
            return formatter.GetString(StringKeys.HealthMemoryMissing);
        return formatter.GetString(StringKeys.HealthValueMissing);
    }

    private string MissingNoteOf(HealthMeasure measure)
    {
        if (measure == HealthMeasure.StartupTime)
            return formatter.GetString(StringKeys.HealthStartupMissingNote);
        if (measure == HealthMeasure.IdleMemory)
            return formatter.GetString(StringKeys.HealthMemoryMissingNote);
        return formatter.GetString(StringKeys.HealthValueMissingNote);
    }

    /// <summary>
    /// The value as the tile shows it: memory with the PC's total next to it.
    /// </summary>
    private string FormatValue(HealthMeasure measure, double value, HealthSnapshot? latest)
    {
        if (measure == HealthMeasure.IdleMemory && latest?.TotalMemoryBytes != null)
            return formatter.Format(StringKeys.HealthMemoryValue, FormatGigabytes(value), FormatGigabytes(latest.TotalMemoryBytes.Value));
        return FormatPlain(measure, value);
    }

    private string FormatPlain(HealthMeasure measure, double value)
    {
        switch (measure)
        {
            case HealthMeasure.StartupTime:
                return formatter.Format(StringKeys.HealthSeconds, Math.Round(value).ToString("N0", CultureInfo.CurrentCulture));
            case HealthMeasure.IdleMemory:
                return FormatGigabytes(value);
            case HealthMeasure.FreeSpace:
                return formatter.FormatWholeSize((long)value);
            default:
                return DisplayFormatter.FormatNumber((long)Math.Round(value));
        }
    }

    /// <summary>
    /// How the latest value differs from the first, as "17 s faster" or "1.6 GB less", or
    /// "No change" when the difference rounds away.
    /// </summary>
    private string DescribeChange(HealthMeasure measure, double first, double latest)
    {
        switch (measure)
        {
            case HealthMeasure.StartupTime:
            {
                long seconds = (long)Math.Round(latest) - (long)Math.Round(first);
                if (seconds == 0)
                    return formatter.GetString(StringKeys.HealthNoChange);
                string amount = Math.Abs(seconds).ToString("N0", CultureInfo.CurrentCulture);
                return formatter.Format(seconds < 0 ? StringKeys.HealthSecondsFaster : StringKeys.HealthSecondsSlower, amount);
            }

            case HealthMeasure.IdleMemory:
            {
                double gigabytes = Math.Round((latest - first) / BytesPerGigabyte, 1);
                if (gigabytes == 0)
                    return formatter.GetString(StringKeys.HealthNoChange);
                return formatter.Format(gigabytes < 0 ? StringKeys.HealthLess : StringKeys.HealthMore, FormatGigabytes(Math.Abs(latest - first)));
            }

            case HealthMeasure.FreeSpace:
            {
                long bytes = (long)(latest - first);
                if (bytes == 0)
                    return formatter.GetString(StringKeys.HealthNoChange);
                long size = Math.Abs(bytes);
                string amount = size >= BytesPerGigabyte ? formatter.FormatWholeSize(size) : formatter.FormatTotalSize(size);
                return formatter.Format(bytes > 0 ? StringKeys.HealthMore : StringKeys.HealthLess, amount);
            }

            default:
            {
                long count = (long)Math.Round(latest) - (long)Math.Round(first);
                if (count == 0)
                    return formatter.GetString(StringKeys.HealthNoChange);
                return formatter.Format(count < 0 ? StringKeys.HealthFewer : StringKeys.HealthMore, DisplayFormatter.FormatNumber(Math.Abs(count)));
            }
        }
    }

    private string FormatGigabytes(double bytes)
    {
        return formatter.Format(StringKeys.SizeGigabytes, (bytes / BytesPerGigabyte).ToString(GigabyteFormat, CultureInfo.CurrentCulture));
    }

    /// <summary>
    /// What the snapshot followed, as the list shows it.
    /// </summary>
    private string DescribeCause(HealthSnapshot snapshot)
    {
        HealthCause? cause = snapshot.Cause;
        switch (snapshot.Trigger)
        {
            case HealthTrigger.FirstRun:
                return formatter.GetString(StringKeys.HealthFirstStart);
            case HealthTrigger.Restart:
                return formatter.GetString(StringKeys.HealthRestarted);
            case HealthTrigger.Clean:
                if (cause?.BytesFreed == null)
                    return formatter.GetString(StringKeys.HealthClean);
                if (cause.Count > 1)
                    return formatter.Format(StringKeys.HealthCleansFreed, cause.Count.ToString(CultureInfo.CurrentCulture), formatter.FormatTotalSize(cause.BytesFreed.Value));
                return formatter.Format(StringKeys.HealthCleanFreed, formatter.FormatTotalSize(cause.BytesFreed.Value));
            case HealthTrigger.Tweak:
                return DescribeTweak(cause);
            case HealthTrigger.Startup:
                return DescribeStartup(cause);
            default:
                return DescribeService(cause);
        }
    }

    private string DescribeTweak(HealthCause? cause)
    {
        if (cause == null)
            return formatter.GetString(StringKeys.HealthTweak);
        if (cause.Count > 1)
            return formatter.Format(StringKeys.HealthTweaks, cause.Count.ToString(CultureInfo.CurrentCulture));

        string? name = null;
        if (cause.Subject != null && tweakNameKeys != null && tweakNameKeys.TryGetValue(cause.Subject, out string? nameKey))
            name = formatter.GetString(nameKey);
        if (string.IsNullOrEmpty(name))
            return formatter.GetString(StringKeys.HealthTweak);
        return formatter.Format(cause.TurnedOn == false ? StringKeys.HealthTweakOff : StringKeys.HealthTweakOn, name);
    }

    private string DescribeStartup(HealthCause? cause)
    {
        if (cause == null || cause.TurnedOn == null)
        {
            if (cause != null && cause.Count > 1)
                return formatter.Format(StringKeys.HealthStartupChanges, cause.Count.ToString(CultureInfo.CurrentCulture));
            return formatter.GetString(StringKeys.HealthStartup);
        }

        bool turnedOn = cause.TurnedOn.Value;
        if (cause.Count == 1 && !string.IsNullOrEmpty(cause.Subject))
            return formatter.Format(turnedOn ? StringKeys.HealthStartupOnOne : StringKeys.HealthStartupOffOne, cause.Subject);
        return formatter.Format(turnedOn ? StringKeys.HealthStartupOn : StringKeys.HealthStartupOff, cause.Count.ToString(CultureInfo.CurrentCulture));
    }

    private string DescribeService(HealthCause? cause)
    {
        if (cause == null)
            return formatter.GetString(StringKeys.HealthService);
        if (cause.Count > 1)
            return formatter.Format(StringKeys.HealthServices, cause.Count.ToString(CultureInfo.CurrentCulture));
        if (string.IsNullOrEmpty(cause.Subject))
            return formatter.GetString(StringKeys.HealthService);

        switch (cause.StartType)
        {
            case ServiceStartType.Automatic:
                return formatter.Format(StringKeys.HealthServiceSetTo, cause.Subject, formatter.GetString(StringKeys.HealthStartAutomatic));
            case ServiceStartType.Manual:
                return formatter.Format(StringKeys.HealthServiceSetTo, cause.Subject, formatter.GetString(StringKeys.HealthStartManual));
            case ServiceStartType.Disabled:
                return formatter.Format(StringKeys.HealthServiceOff, cause.Subject);
            default:
                return formatter.Format(StringKeys.HealthServiceNamed, cause.Subject);
        }
    }

    /// <summary>
    /// "today at 14:02", "yesterday at 09:40" or "on 18 December at 09:40".
    /// </summary>
    private string DescribeWhen(DateTimeOffset time)
    {
        string clock = DisplayFormatter.FormatTime(time);
        int daysAgo = DaysAgo(time);
        if (daysAgo == 0)
            return formatter.Format(StringKeys.HealthWhenToday, clock);
        if (daysAgo == 1)
            return formatter.Format(StringKeys.HealthWhenYesterday, clock);
        return formatter.Format(StringKeys.HealthWhenDate, FormatDayMonth(time), clock);
    }

    /// <summary>
    /// "Today, 14:02", "Yesterday, 09:40" or "18 December, 09:40".
    /// </summary>
    private string DescribeRowTime(DateTimeOffset time)
    {
        string clock = DisplayFormatter.FormatTime(time);
        int daysAgo = DaysAgo(time);
        if (daysAgo == 0)
            return formatter.Format(StringKeys.HealthRowToday, clock);
        if (daysAgo == 1)
            return formatter.Format(StringKeys.HealthRowYesterday, clock);
        return formatter.Format(StringKeys.HealthRowDate, FormatDayMonth(time), clock);
    }

    /// <summary>
    /// The day and month, with the year when it is not this year.
    /// </summary>
    private string FormatDayMonth(DateTimeOffset time)
    {
        bool isThisYear = time.ToLocalTime().Year == timeProvider.GetUtcNow().ToLocalTime().Year;
        return FormatDate(time, isThisYear ? StringKeys.HealthDayMonth : StringKeys.HealthDayMonthYear);
    }

    private string FormatDate(DateTimeOffset time, string formatKey)
    {
        return time.ToLocalTime().ToString(formatter.GetString(formatKey), CultureInfo.CurrentCulture);
    }

    private int DaysAgo(DateTimeOffset time)
    {
        DateTime today = timeProvider.GetUtcNow().ToLocalTime().Date;
        return (int)(today - time.ToLocalTime().Date).TotalDays;
    }

    private bool IsToday(DateTimeOffset time)
    {
        return DaysAgo(time) == 0;
    }

    /// <summary>
    /// The values Home's dashboard shows from the snapshots.
    /// </summary>
    private void ShowDashboard(List<HealthSnapshot> ordered, HealthSnapshot? first, HealthSnapshot? latest)
    {
        HealthTrendPoint? memory = HealthTrends.Latest(ordered, HealthMeasure.IdleMemory);
        long? totalMemory = latest?.TotalMemoryBytes;

        if (memory != null && totalMemory != null && totalMemory.Value > 0)
        {
            double percent = memory.Value * 100d / totalMemory.Value;
            MemoryValue = FormatGigabytes(memory.Value);
            MemoryPercent = percent;
            MemoryFoot = formatter.Format(StringKeys.HomeMemoryFoot, Math.Round(percent), FormatGigabytes(totalMemory.Value));
            IsMemoryHigh = percent >= HighMemoryPercent;
        }
        else
        {
            MemoryValue = formatter.GetString(StringKeys.HealthValueMissing);
            MemoryPercent = 0;
            MemoryFoot = MemoryTile?.NoteText ?? string.Empty;
            IsMemoryHigh = false;
        }

        HealthTrendPoint? apps = HealthTrends.Latest(ordered, HealthMeasure.StartupApps);
        StartupAppsValue = apps == null ? formatter.GetString(StringKeys.HealthValueMissing) : DisplayFormatter.FormatNumber((long)Math.Round(apps.Value));
        SinceText = first == null ? formatter.GetString(StringKeys.HomeTrendsNone) : formatter.Format(StringKeys.HomeTrendsSince, FormatDayMonth(first.TakenAt));
        SnapshotsText = formatter.FormatCount(ordered.Count, StringKeys.HomeSnapshotsOne, StringKeys.HomeSnapshots);
        SelectedTrend = TrendAt(TrendIndex);
    }

    private HealthTile? TrendAt(int index)
    {
        return index switch
        {
            1 => MemoryTile,
            2 => ProcessesTile,
            3 => AppsTile,
            4 => StartupTile,
            _ => SpaceTile
        };
    }

    private void Reload()
    {
        _ = LoadAsync(CancellationToken.None);
    }
    #endregion

    #region Partial Methods
    partial void OnTrendIndexChanged(int value)
    {
        SelectedTrend = TrendAt(value);
    }
    #endregion

    #region Event Handlers
    private void OnSnapshotsChanged(object? sender, EventArgs e)
    {
        if (context == null)
        {
            Reload();
            return;
        }

        context.Post(_ => Reload(), null);
    }
    #endregion

    #region Static Methods
    private static string GlyphOf(HealthMeasure measure)
    {
        switch (measure)
        {
            case HealthMeasure.StartupTime:
                return StartupGlyph;
            case HealthMeasure.RunningProcesses:
                return ProcessesGlyph;
            case HealthMeasure.IdleMemory:
                return MemoryGlyph;
            case HealthMeasure.StartupApps:
                return AppsGlyph;
            default:
                return SpaceGlyph;
        }
    }

    private static string AfterKeyOf(HealthTrigger trigger)
    {
        switch (trigger)
        {
            case HealthTrigger.FirstRun:
                return StringKeys.HealthAfterFirstRun;
            case HealthTrigger.Restart:
                return StringKeys.HealthAfterRestart;
            case HealthTrigger.Clean:
                return StringKeys.HealthAfterClean;
            case HealthTrigger.Tweak:
                return StringKeys.HealthAfterTweak;
            case HealthTrigger.Startup:
                return StringKeys.HealthAfterStartup;
            default:
                return StringKeys.HealthAfterService;
        }
    }

    private static bool IsImproved(HealthMeasure measure, double first, double latest)
    {
        if (measure == HealthMeasure.FreeSpace)
            return latest > first;
        return latest < first;
    }
    #endregion
}
