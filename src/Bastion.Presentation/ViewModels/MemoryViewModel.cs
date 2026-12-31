using System.Collections.ObjectModel;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Optimize, Memory: how much memory is in use, a button that frees what background apps
/// are not using, and the apps worth closing for more. Every number is read from Windows;
/// what was freed is the measured rise in available memory. Figma: Optimize - Memory.
/// </summary>
public sealed partial class MemoryViewModel : ObservableObject
{
    #region Constants
    private const string AppAutomationPrefix = "MemoryApp";
    #endregion

    #region Static Fields
    /// <summary>
    /// How long an app is given to close, or to ask to save, before the list is read again.
    /// </summary>
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(2);
    #endregion

    #region Fields
    private readonly MemoryBooster booster;
    private readonly IDialogService dialogs;
    private readonly DisplayFormatter formatter;
    private readonly TimeProvider timeProvider;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string InUseText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TotalText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double UsedPercent { get; set; }

    [ObservableProperty]
    public partial string FootText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMemoryNormal))]
    public partial bool IsMemoryHigh { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(FreeUpCommand))]
    public partial bool IsFreeing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    public partial string ResultText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoApps))]
    public partial bool HasApps { get; set; }

    [ObservableProperty]
    public partial bool IsLoaded { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<MemoryAppRowViewModel> Apps { get; } = [];

    public bool IsMemoryNormal
    {
        get
        {
            return !IsMemoryHigh;
        }
    }

    public bool IsIdle
    {
        get
        {
            return !IsFreeing;
        }
    }

    public bool HasResult
    {
        get
        {
            return ResultText.Length > 0;
        }
    }

    public bool HasNoApps
    {
        get
        {
            return IsLoaded && !HasApps;
        }
    }
    #endregion

    public MemoryViewModel(MemoryBooster booster, IDialogService dialogs, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.booster = booster;
        this.dialogs = dialogs;
        formatter = new DisplayFormatter(strings);
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    /// <summary>
    /// Reads memory and the apps using it. Listing processes reads every one of them, so it
    /// runs off the window's thread.
    /// </summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        (MemoryStatus status, IReadOnlyList<MemoryApp> apps) = await Task.Run(() => (booster.ReadStatus(), booster.Suggest()), cancellationToken);
        ShowStatus(status);
        ShowApps(apps);
        IsLoaded = true;
        OnPropertyChanged(nameof(HasNoApps));
    }

    /// <summary>
    /// Reads memory again, cheaply, so the card follows Windows while the page is open.
    /// </summary>
    public void RefreshStatus()
    {
        ShowStatus(booster.ReadStatus());
    }
    #endregion

    #region Private Methods
    private bool CanFreeUp()
    {
        return !IsFreeing;
    }

    [RelayCommand(CanExecute = nameof(CanFreeUp))]
    private async Task FreeUpAsync()
    {
        IsFreeing = true;
        ResultText = formatter.GetString(StringKeys.MemoryFreeing);

        try
        {
            MemoryFreeResult result = await Task.Run(() => booster.FreeUpAsync(CancellationToken.None));
            string time = DisplayFormatter.FormatTime(timeProvider.GetLocalNow());
            ResultText = result.FreedBytes > 0 ? formatter.Format(StringKeys.MemoryFreedAt, formatter.FormatTotalSize(result.FreedBytes), time) : formatter.Format(StringKeys.MemoryNothingFreed, time);
            ShowStatus(result.After);
            ShowApps(await Task.Run(booster.Suggest));
        }
        finally
        {
            IsFreeing = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await LoadAsync(CancellationToken.None);
    }

    private async Task ActAsync(MemoryAppRowViewModel row)
    {
        MemoryApp app = row.App;

        if (app.HasWindow)
        {
            int asked = booster.Close(app);
            ResultText = formatter.Format(asked > 0 ? StringKeys.MemoryAskedToClose : StringKeys.MemoryNotClosed, row.Name);
        }
        else
        {
            int count = app.Processes.Count;
            string size = formatter.FormatTotalSize(app.Bytes);
            string message = formatter.FormatPlural(count, StringKeys.MemoryEndMessageOne, StringKeys.MemoryEndMessage, row.Name, size, count);
            if (!await dialogs.ConfirmAsync(formatter.Format(StringKeys.MemoryEndTitle, row.Name), message, formatter.GetString(StringKeys.MemoryEndConfirm), formatter.GetString(StringKeys.MemoryCancel)))
                return;

            int ended = booster.End(app);
            ResultText = formatter.Format(ended > 0 ? StringKeys.MemoryEnded : StringKeys.MemoryNotEnded, row.Name);
        }

        await Task.Delay(CloseWait, timeProvider);
        await LoadAsync(CancellationToken.None);
    }

    private void ShowStatus(MemoryStatus status)
    {
        InUseText = formatter.FormatTotalSize(status.InUseBytes);
        TotalText = formatter.Format(StringKeys.MemoryInUseOf, formatter.FormatWholeSize(status.TotalBytes));
        UsedPercent = Math.Round(status.UsedPercent);
        FootText = formatter.Format(StringKeys.MemoryFoot, Math.Round(status.UsedPercent), formatter.FormatTotalSize(status.AvailableBytes), formatter.FormatTotalSize(status.CachedBytes));
        IsMemoryHigh = status.UsedPercent >= MemoryRules.HighPercent;
    }

    private void ShowApps(IReadOnlyList<MemoryApp> apps)
    {
        Apps.Clear();

        for (int index = 0; index < apps.Count; index++)
        {
            MemoryApp app = apps[index];
            string processes = formatter.FormatCount(app.Processes.Count, StringKeys.MemoryProcessCountOne, StringKeys.MemoryProcessCount);
            string where = formatter.GetString(app.HasWindow ? StringKeys.MemoryOpenWindow : StringKeys.MemoryInBackground);
            string detail = formatter.Format(StringKeys.MemoryAppDetail, formatter.FormatTotalSize(app.Bytes), processes, where);
            string buttonText = formatter.GetString(app.HasWindow ? StringKeys.MemoryClose : StringKeys.MemoryEnd);
            string buttonName = formatter.Format(app.HasWindow ? StringKeys.MemoryCloseName : StringKeys.MemoryEndName, app.Name);
            MemoryAppRowViewModel? row = null;
            AsyncRelayCommand command = new AsyncRelayCommand(() => ActAsync(row!));
            row = new MemoryAppRowViewModel(app, app.Name, detail, buttonText, buttonName, AppAutomationPrefix + index, command);
            Apps.Add(row);
        }

        HasApps = Apps.Count > 0;
    }
    #endregion
}
