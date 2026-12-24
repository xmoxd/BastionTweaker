using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Gaming page's Graphics tab: the Nvidia card, its driver and global settings, each
/// display, and the catalog's recommendations. Bastion changes no graphics setting here;
/// each recommendation only opens the Nvidia app or the Windows settings page.
/// </summary>
public sealed partial class GraphicsViewModel : ObservableObject
{
    #region Constants
    private const int DaysInMonth = 30;
    private const int DaysInYear = 365;
    private const int MonthsInYear = 12;
    #endregion

    #region Fields
    private readonly IGraphicsInventorySource inventorySource;
    private readonly GraphicsAdvisor advisor;
    private readonly IShellLauncher shell;
    private readonly DisplayFormatter formatter;
    private readonly TimeProvider timeProvider;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial bool HasRead { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoNvidia))]
    public partial bool HasNvidia { get; set; }

    [ObservableProperty]
    public partial string CardName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DriverText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string VerticalSyncText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LowLatencyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PowerText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FrameRateText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SettingsNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NoNvidiaMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RecommendationsIntro { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasNoRecommendations { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<DisplayLine> Displays { get; } = [];

    public ObservableCollection<RecommendationRowViewModel> Recommendations { get; } = [];

    public bool HasNoNvidia
    {
        get
        {
            return HasRead && !HasNvidia;
        }
    }

    public string RecommendationsEmptyText
    {
        get
        {
            return formatter.GetString(StringKeys.GraphicsNothingToRecommend);
        }
    }

    public bool IsShown
    {
        get
        {
            return HasRead && !IsLoading;
        }
    }
    #endregion

    public GraphicsViewModel(IGraphicsInventorySource inventorySource, GraphicsAdvisor advisor, IShellLauncher shell, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.inventorySource = inventorySource;
        this.advisor = advisor;
        this.shell = shell;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
    }

    #region Public Methods
    /// <summary>
    /// Reads the graphics card, displays and settings again, off the UI thread, and shows
    /// what the catalog recommends for them.
    /// </summary>
    public async Task LoadAsync()
    {
        if (IsLoading)
            return;

        IsLoading = true;

        try
        {
            GraphicsInventory inventory = await Task.Run(inventorySource.Read);
            IReadOnlyList<GraphicsAdvice> advice = advisor.Advise(inventory);
            Show(inventory, advice);
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// What one recommendation says now, with the reader's values put into the catalog's
    /// wording in the person's language.
    /// </summary>
    public string DescribeNow(GraphicsAdvice advice)
    {
        if (advice.NowNotRead)
            return formatter.GetString(StringKeys.GraphicsNotRead);

        Dictionary<string, string> values = new Dictionary<string, string>(advice.Values, StringComparer.Ordinal);

        if (values.TryGetValue("vsync", out string? vsync) && Enum.TryParse(vsync, out VerticalSyncMode verticalSync))
            values["vsync"] = DescribeInlineVerticalSync(verticalSync);

        if (values.TryGetValue("lowLatency", out string? lowLatency) && Enum.TryParse(lowLatency, out LowLatencyMode latency))
            values["lowLatency"] = DescribeLowLatency(latency);

        if (values.TryGetValue("power", out string? power) && Enum.TryParse(power, out PowerManagementMode management))
            values["power"] = DescribePower(management);

        if (values.TryGetValue("limit", out string? limit))
            values["limit"] = limit == "0" ? formatter.GetString(StringKeys.GraphicsNoLimit) : formatter.Format(StringKeys.GraphicsFrameRate, limit);

        if (values.TryGetValue("days", out string? days) && int.TryParse(days, NumberStyles.Integer, CultureInfo.InvariantCulture, out int age))
            values["age"] = DescribeAge(age);

        return GraphicsAdvisor.Fill(advice.Rule.Now, values);
    }
    #endregion

    #region Private Methods
    private void Show(GraphicsInventory inventory, IReadOnlyList<GraphicsAdvice> advice)
    {
        GraphicsCard? nvidia = inventory.Cards.FirstOrDefault(card => card.Vendor == GpuVendor.Nvidia);
        HasNvidia = nvidia != null;
        HasRead = true;

        if (nvidia != null)
        {
            CardName = nvidia.Name;
            DriverText = DescribeDriver(nvidia);
            ShowSettings(inventory);
        }
        else
        {
            GraphicsCard? other = inventory.Cards.FirstOrDefault();
            NoNvidiaMessage = other == null ? formatter.GetString(StringKeys.GraphicsNoNvidiaUnknown) : formatter.Format(StringKeys.GraphicsNoNvidiaMessage, other.Name);
        }

        Displays.Clear();

        foreach (DisplayInfo display in inventory.Displays.OrderByDescending(display => display.IsPrimary))
            Displays.Add(DescribeDisplay(display, inventory));

        RecommendationsIntro = formatter.GetString(HasNvidia ? StringKeys.GraphicsIntroNvidia : StringKeys.GraphicsIntroWindows);
        Recommendations.Clear();

        foreach (GraphicsAdvice item in advice)
            Recommendations.Add(Describe(item, inventory.NvidiaAppInstalled));

        HasNoRecommendations = Recommendations.Count == 0;
    }

    private void ShowSettings(GraphicsInventory inventory)
    {
        NvidiaGlobalSettings? settings = inventory.NvidiaState == NvidiaSettingsState.Read ? inventory.Nvidia : null;

        if (settings == null)
        {
            string notRead = formatter.GetString(StringKeys.GraphicsNotRead);
            VerticalSyncText = notRead;
            LowLatencyText = notRead;
            PowerText = notRead;
            FrameRateText = notRead;
        }
        else
        {
            VerticalSyncText = DescribeVerticalSync(settings.VerticalSync);
            LowLatencyText = DescribeLowLatency(settings.LowLatency);
            PowerText = DescribePower(settings.PowerManagement);
            FrameRateText = settings.MaxFrameRate > 0 ? formatter.Format(StringKeys.GraphicsFrameRate, DisplayFormatter.FormatNumber(settings.MaxFrameRate)) : formatter.GetString(StringKeys.GraphicsFrameRateOff);
        }

        string note = formatter.GetString(settings == null ? StringKeys.GraphicsSettingsNotRead : StringKeys.GraphicsSettingsRead);

        if (!inventory.NvidiaAppInstalled)
            note += " " + formatter.GetString(StringKeys.GraphicsNoNvidiaApp);

        SettingsNote = note;
    }

    private RecommendationRowViewModel Describe(GraphicsAdvice advice, bool nvidiaAppInstalled)
    {
        GraphicsRule rule = advice.Rule;
        IRelayCommand? open = null;
        string actionText = string.Empty;

        if (rule.Action == GraphicsAction.NvidiaApp && nvidiaAppInstalled)
        {
            open = new RelayCommand(shell.OpenNvidiaApp);
            actionText = formatter.GetString(StringKeys.GraphicsOpenNvidiaApp);
        }
        else if (rule.Action == GraphicsAction.WindowsSettings && rule.SettingsUri != null)
        {
            string uri = rule.SettingsUri;
            open = new RelayCommand(() => shell.OpenAppLink(uri));
            actionText = formatter.GetString(StringKeys.GraphicsOpenWindowsSettings);
        }

        return new RecommendationRowViewModel
        {
            Id = rule.Id,
            Title = rule.Title,
            Confidence = advice.Confidence,
            ConfidenceText = formatter.GetString(advice.Confidence switch
            {
                AdviceConfidence.High => StringKeys.GraphicsConfidenceHigh,
                AdviceConfidence.Medium => StringKeys.GraphicsConfidenceMedium,
                _ => StringKeys.GraphicsConfidenceLow
            }),
            NowText = DescribeNow(advice),
            SuggestedText = GraphicsAdvisor.Fill(rule.Suggested, advice.Values),
            Reason = advice.Reason,
            SourceText = DescribeSources(rule.Sources),
            ActionText = actionText,
            OpenCommand = open
        };
    }

    /// <summary>
    /// "Source: Nvidia, "How To Reduce Lag"; "Manage 3D Settings (reference)"", with the
    /// titles of one publisher together.
    /// </summary>
    private string DescribeSources(IReadOnlyList<GraphicsSource> sources)
    {
        string separator = formatter.GetString(StringKeys.GraphicsSourceSeparator);
        IEnumerable<string> publishers = sources
            .GroupBy(source => source.Publisher, StringComparer.Ordinal)
            .Select(group => formatter.Format(StringKeys.GraphicsSourcePublisher, group.Key, string.Join(separator, group.Select(source => formatter.Format(StringKeys.GraphicsSourceTitle, source.Title)))));
        return formatter.Format(StringKeys.GraphicsSource, string.Join(separator, publishers));
    }

    private string DescribeDriver(GraphicsCard card)
    {
        if (card.DriverVersion == null)
            return formatter.GetString(StringKeys.GraphicsDriverNotRead);

        if (card.DriverDate == null)
            return formatter.Format(StringKeys.GraphicsDriverNoDate, card.DriverVersion);

        DateOnly released = card.DriverDate.Value;
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        string date = released.ToString(formatter.GetString(StringKeys.GraphicsDateFormat), CultureInfo.CurrentCulture);
        return formatter.Format(StringKeys.GraphicsDriver, card.DriverVersion, date, DescribeAge(today.DayNumber - released.DayNumber));
    }

    private DisplayLine DescribeDisplay(DisplayInfo display, GraphicsInventory inventory)
    {
        // Screen sizes are written without digit grouping, as Windows writes them: 2560 × 1440.
        string width = display.Width.ToString(CultureInfo.CurrentCulture);
        string height = display.Height.ToString(CultureInfo.CurrentCulture);
        string detail = formatter.Format(display.IsPrimary ? StringKeys.GraphicsMainDisplay : StringKeys.GraphicsResolution, width, height);
        string refresh = formatter.Format(StringKeys.GraphicsRefresh, DisplayFormatter.FormatNumber(display.RefreshHz), DisplayFormatter.FormatNumber(Math.Max(display.RefreshHz, display.HighestRefreshHz)));
        return new DisplayLine(display.Name, detail, refresh, DescribeVariableRefresh(display, inventory), DescribeHdr(display));
    }

    private string DescribeVariableRefresh(DisplayInfo display, GraphicsInventory inventory)
    {
        if (display.VariableRefresh == VariableRefreshSupport.NotSupported)
            return formatter.GetString(StringKeys.GraphicsNotSupported);

        if (display.VariableRefresh == VariableRefreshSupport.Unknown)
            return formatter.GetString(StringKeys.GraphicsUnknown);

        bool? gsync = HasNvidia && inventory.NvidiaState == NvidiaSettingsState.Read ? inventory.Nvidia?.GSync : null;

        if (gsync == null)
            return formatter.GetString(StringKeys.GraphicsSupported);

        return formatter.GetString(gsync.Value ? StringKeys.GraphicsGSyncOn : StringKeys.GraphicsGSyncOff);
    }

    private string DescribeHdr(DisplayInfo display)
    {
        if (display.HdrSupported == null)
            return formatter.GetString(StringKeys.GraphicsUnknown);

        if (!display.HdrSupported.Value)
            return formatter.GetString(StringKeys.GraphicsNotSupported);

        if (display.HdrOn == null)
            return formatter.GetString(StringKeys.GraphicsSupported);

        return formatter.GetString(display.HdrOn.Value ? StringKeys.GraphicsHdrOn : StringKeys.GraphicsHdrOff);
    }

    /// <summary>
    /// "12 days", "9 months", "2 years", counted the way people say them.
    /// </summary>
    private string DescribeAge(int days)
    {
        if (days < 1)
            return formatter.GetString(StringKeys.GraphicsUnderDay);

        if (days < DaysInMonth * 2)
            return formatter.FormatPlural(days, StringKeys.GraphicsDaysOne, StringKeys.GraphicsDays, DisplayFormatter.FormatNumber(days));

        int months = days / DaysInMonth;

        if (days < DaysInYear * 2)
            return formatter.FormatPlural(months, StringKeys.GraphicsMonthsOne, StringKeys.GraphicsMonths, DisplayFormatter.FormatNumber(months));

        int years = months / MonthsInYear;
        return formatter.FormatPlural(years, StringKeys.GraphicsYearsOne, StringKeys.GraphicsYears, DisplayFormatter.FormatNumber(years));
    }

    private string DescribeVerticalSync(VerticalSyncMode mode)
    {
        return formatter.GetString(mode switch
        {
            VerticalSyncMode.ApplicationSetting => StringKeys.GraphicsVsyncApplication,
            VerticalSyncMode.Off => StringKeys.GraphicsVsyncOff,
            VerticalSyncMode.On => StringKeys.GraphicsVsyncOn,
            VerticalSyncMode.Fast => StringKeys.GraphicsVsyncFast,
            _ => StringKeys.GraphicsVsyncOther
        });
    }

    private string DescribeInlineVerticalSync(VerticalSyncMode mode)
    {
        return formatter.GetString(mode switch
        {
            VerticalSyncMode.ApplicationSetting => StringKeys.GraphicsVsyncInlineApplication,
            VerticalSyncMode.Off => StringKeys.GraphicsVsyncInlineOff,
            VerticalSyncMode.On => StringKeys.GraphicsVsyncInlineOn,
            VerticalSyncMode.Fast => StringKeys.GraphicsVsyncInlineFast,
            _ => StringKeys.GraphicsVsyncInlineOther
        });
    }

    private string DescribeLowLatency(LowLatencyMode mode)
    {
        return formatter.GetString(mode switch
        {
            LowLatencyMode.On => StringKeys.GraphicsLowLatencyOn,
            LowLatencyMode.Ultra => StringKeys.GraphicsLowLatencyUltra,
            _ => StringKeys.GraphicsLowLatencyOff
        });
    }

    private string DescribePower(PowerManagementMode mode)
    {
        return formatter.GetString(mode switch
        {
            PowerManagementMode.Normal => StringKeys.GraphicsPowerNormal,
            PowerManagementMode.Adaptive => StringKeys.GraphicsPowerAdaptive,
            PowerManagementMode.PreferMaximumPerformance => StringKeys.GraphicsPowerMaximum,
            _ => StringKeys.GraphicsPowerOther
        });
    }
    #endregion
}
