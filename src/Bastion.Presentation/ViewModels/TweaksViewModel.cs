using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Messages;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Tweaks page: the tweaks offered on this Windows build in four groups, each with a
/// toggle, the banner when Windows has reset applied tweaks, and "Recommended for this PC",
/// which applies every Safe tweak that is off after a confirmation listing them.
///
/// Tweaks are applied in Bastion's own process through <see cref="TweakManager"/>, which
/// records the previous value first, so each one can be turned back here or from History.
/// </summary>
public sealed partial class TweaksViewModel : ObservableObject
{
    #region Constants
    private const string Bullet = "\u2022  ";
    #endregion

    #region Fields
    private readonly TweakManager manager;
    private readonly ITweakMeasurements measurements;
    private readonly IDialogService dialogs;
    private readonly IMessenger messenger;
    private readonly DisplayFormatter formatter;
    private readonly List<TweakRowViewModel> rows = [];
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReset))]
    public partial int ResetCount { get; set; }

    [ObservableProperty]
    public partial string ResetTitle { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string MessageText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public ObservableCollection<TweakGroupViewModel> Groups { get; } = [];

    public bool HasReset
    {
        get
        {
            return ResetCount > 0;
        }
    }

    public bool HasMessage
    {
        get
        {
            return MessageText.Length > 0;
        }
    }
    #endregion

    public TweaksViewModel(TweakManager manager, ITweakMeasurements measurements, IDialogService dialogs, ILocalizedStrings strings, IMessenger messenger)
    {
        this.manager = manager;
        this.measurements = measurements;
        this.dialogs = dialogs;
        this.messenger = messenger;
        formatter = new DisplayFormatter(strings);
        Groups.Add(new TweakGroupViewModel(TweakGroup.Performance, formatter.GetString(StringKeys.TweaksGroupPerformance), formatter.GetString(StringKeys.TweaksGroupPerformanceDetail)));
        Groups.Add(new TweakGroupViewModel(TweakGroup.Privacy, formatter.GetString(StringKeys.TweaksGroupPrivacy), formatter.GetString(StringKeys.TweaksGroupPrivacyDetail)));
        Groups.Add(new TweakGroupViewModel(TweakGroup.Annoyances, formatter.GetString(StringKeys.TweaksGroupAnnoyances), formatter.GetString(StringKeys.TweaksGroupAnnoyancesDetail)));
        Groups.Add(new TweakGroupViewModel(TweakGroup.FileExplorer, formatter.GetString(StringKeys.TweaksGroupFileExplorer), formatter.GetString(StringKeys.TweaksGroupFileExplorerDetail)));
    }

    #region Public Methods
    /// <summary>
    /// Reads every tweak's state and compares the applied ones with the machine, off the
    /// UI thread.
    /// </summary>
    public async Task LoadAsync()
    {
        IsLoading = true;

        try
        {
            IReadOnlyList<TweakStatus> statuses = await Task.Run(() => manager.ReadAllAsync(CancellationToken.None));
            IReadOnlyList<TweakStatus> drifted = await Task.Run(() => manager.FindDriftAsync(CancellationToken.None));
            PageFileMeasurement? pageFile = await Task.Run(measurements.MeasurePageFile);
            long? hibernationSaving = await Task.Run(measurements.MeasureHibernationSaving);
            ShowRows(statuses, pageFile, hibernationSaving);
            ShowReset(drifted.Count);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageText = exception.Message;
        }

        IsLoading = false;
    }
    #endregion

    #region Private Methods
    private void ShowRows(IReadOnlyList<TweakStatus> statuses, PageFileMeasurement? pageFile, long? hibernationSaving)
    {
        string safe = formatter.GetString(StringKeys.TweaksRiskSafe);
        string yourChoice = formatter.GetString(StringKeys.TweaksRiskYourChoice);
        string restart = formatter.GetString(StringKeys.TweaksRestartNeeded);
        rows.Clear();

        foreach (TweakGroupViewModel group in Groups)
            group.Rows.Clear();

        foreach (TweakStatus status in statuses)
        {
            TweakDefinition definition = status.Definition;
            string explanation = ExplanationOf(definition, status.State, pageFile, hibernationSaving);
            TweakRowViewModel row = new TweakRowViewModel(status, formatter.GetString(definition.NameKey), explanation, definition.Risk == TweakRisk.Safe ? safe : yourChoice, restart, ChangeStateAsync);
            rows.Add(row);
            Groups.FirstOrDefault(group => group.Group == definition.Group)?.Rows.Add(row);
        }

        foreach (TweakGroupViewModel group in Groups)
            group.HasRows = group.Rows.Count > 0;
    }

    /// <summary>
    /// The page file and hibernation tweaks say what they would do on this PC while they
    /// are off and a measurement is there; otherwise the catalog's explanation.
    /// </summary>
    private string ExplanationOf(TweakDefinition definition, TweakState state, PageFileMeasurement? pageFile, long? hibernationSaving)
    {
        if (state == TweakState.Off && pageFile != null && string.Equals(definition.Measurement, SystemTweakMeasurements.PageFileMeasurement, StringComparison.Ordinal))
            return formatter.Format(StringKeys.TweakFixedPageFileMeasured, formatter.FormatCompactSize(pageFile.PeakBytes), formatter.FormatWholeSize(pageFile.FixedBytes));

        if (state == TweakState.Off && hibernationSaving is long saving && string.Equals(definition.Measurement, SystemTweakMeasurements.HibernationFileMeasurement, StringComparison.Ordinal))
            return formatter.Format(StringKeys.TweakReducedHibernationMeasured, formatter.FormatCompactSize(saving));

        return formatter.GetString(definition.ExplanationKey);
    }

    private void ShowReset(int count)
    {
        ResetCount = count;
        messenger.Send(new TweakResetCountMessage(count));
        ResetTitle = count == 0 ? string.Empty : formatter.FormatCount(count, StringKeys.TweaksResetTitleOne, StringKeys.TweaksResetTitle);
    }

    private async Task ChangeStateAsync(TweakRowViewModel row, bool on)
    {
        row.CanToggle = false;
        MessageText = string.Empty;
        TweakChangeResult result = await Task.Run(() => on ? manager.TurnOnAsync(row.Definition.Id, CancellationToken.None) : manager.TurnOffAsync(row.Definition.Id, CancellationToken.None));

        if (result is not (TweakChangeResult.Changed or TweakChangeResult.Unchanged))
        {
            row.Restore(!on);
            MessageText = MessageFor(result, row.Name);
        }

        row.CanToggle = true;
    }

    private string MessageFor(TweakChangeResult result, string name)
    {
        return result switch
        {
            TweakChangeResult.NoDesktopUser => formatter.Format(StringKeys.TweaksNoDesktopUser, name),
            TweakChangeResult.NotOffered => formatter.Format(StringKeys.TweaksNotOffered, name),
            _ => formatter.Format(StringKeys.TweaksFailed, name)
        };
    }

    [RelayCommand]
    private async Task ApplyAgainAsync()
    {
        IsBusy = true;
        await Task.Run(() => manager.ApplyAgainAsync(CancellationToken.None));
        IsBusy = false;
        await LoadAsync();
    }

    [RelayCommand]
    private void DismissReset()
    {
        ResetCount = 0;
        messenger.Send(new TweakResetCountMessage(0));
    }

    /// <summary>
    /// Applies every Safe tweak that is off, after a confirmation that lists them.
    /// </summary>
    [RelayCommand]
    private async Task ApplyRecommendedAsync()
    {
        List<TweakRowViewModel> recommended = rows.Where(row => row.IsSafe && !row.IsOn).ToList();
        MessageText = string.Empty;

        if (recommended.Count == 0)
        {
            MessageText = formatter.GetString(StringKeys.TweaksRecommendedNone);
            return;
        }

        string list = string.Join(Environment.NewLine, recommended.Select(row => Bullet + row.Name));
        string restart = formatter.GetString(recommended.Any(row => row.RestartNeeded) ? StringKeys.TweaksRecommendedRestart : StringKeys.TweaksRecommendedNoRestart);
        string count = recommended.Count.ToString("N0", CultureInfo.CurrentCulture);
        bool confirmed = await dialogs.ConfirmAsync(formatter.FormatPlural(recommended.Count, StringKeys.TweaksRecommendedTitleOne, StringKeys.TweaksRecommendedTitle, count), formatter.Format(StringKeys.TweaksRecommendedMessage, list, restart), formatter.FormatPlural(recommended.Count, StringKeys.TweaksRecommendedConfirmOne, StringKeys.TweaksRecommendedConfirm, count), formatter.GetString(StringKeys.TweaksCancel));

        if (!confirmed)
            return;

        IsBusy = true;
        List<string> failed = [];

        foreach (TweakRowViewModel row in recommended)
        {
            TweakChangeResult result = await Task.Run(() => manager.TurnOnAsync(row.Definition.Id, CancellationToken.None));

            if (result is TweakChangeResult.Changed or TweakChangeResult.Unchanged)
            {
                row.Restore(true);
            }
            else
            {
                failed.Add(MessageFor(result, row.Name));
            }
        }

        MessageText = string.Join(" ", failed);
        IsBusy = false;
    }
    #endregion
}
