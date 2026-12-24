using System.Collections.ObjectModel;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Locked files page: choose a file or folder, see which apps and services hold it, close
/// or end them, then move it to the Recycle Bin, delete it permanently or delete it at the
/// next restart.
///
/// Looking for holders always ends with an answer the page can show: nothing holding,
/// held, refused, or "couldn't finish checking" when the search ran out of time or failed.
///
/// Every action goes through <see cref="UnlockManager"/>, which judges the final path
/// again and, for a process, checks it is still the one listed and still not one Windows,
/// the antivirus or Bastion needs. The processes stay open while they are listed and are
/// released when another path is chosen. After each action the holders are listed again.
/// </summary>
public sealed partial class UnlockViewModel : ObservableObject, IDisposable
{
    #region Static Fields
    private static readonly Dictionary<UnlockRefusalReason, string> pathRefusalKeys = new Dictionary<UnlockRefusalReason, string>
    {
        [UnlockRefusalReason.NotFound] = StringKeys.UnlockRefusedNotFound,
        [UnlockRefusalReason.WindowsFolder] = StringKeys.UnlockRefusedWindowsFolder,
        [UnlockRefusalReason.ProgramFiles] = StringKeys.UnlockRefusedProgramFiles,
        [UnlockRefusalReason.ProtectedFolder] = StringKeys.UnlockRefusedProtectedFolder,
        [UnlockRefusalReason.DriveRoot] = StringKeys.UnlockRefusedDriveRoot,
        [UnlockRefusalReason.BastionFiles] = StringKeys.UnlockRefusedBastionFiles
    };

    private static readonly Dictionary<UnlockRefusalReason, string> processRefusalKeys = new Dictionary<UnlockRefusalReason, string>
    {
        [UnlockRefusalReason.CriticalProcess] = StringKeys.UnlockRefusedCriticalProcess,
        [UnlockRefusalReason.Antivirus] = StringKeys.UnlockRefusedAntivirus,
        [UnlockRefusalReason.Bastion] = StringKeys.UnlockRefusedBastion,
        [UnlockRefusalReason.WindowsService] = StringKeys.UnlockRefusedWindowsService,
        [UnlockRefusalReason.ProcessChanged] = StringKeys.UnlockRefusedProcessChanged,
        [UnlockRefusalReason.NoAccess] = StringKeys.UnlockRefusedNoAccess
    };
    #endregion

    #region Fields
    private readonly UnlockManager manager;
    private readonly IFolderPicker picker;
    private readonly IDialogService dialogs;
    private readonly DisplayFormatter formatter;
    private UnlockInspection? inspection;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string PathText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNothingChosen), nameof(IsChecking), nameof(IsNothingHolding), nameof(IsHeld), nameof(IsRefused), nameof(ShowsDeleteCard))]
    public partial UnlockPageState State { get; set; }

    [ObservableProperty]
    public partial string RefusalTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RefusalText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NothingHoldingTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AppsDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowsIncomplete { get; set; }

    [ObservableProperty]
    public partial string IncompleteText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DeleteTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DeleteDetail { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string MessageText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDoneMessage))]
    public partial string DoneText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasApps { get; set; }

    [ObservableProperty]
    public partial bool HasServices { get; set; }

    [ObservableProperty]
    public partial bool CanDelete { get; set; }

    [ObservableProperty]
    public partial bool CanDeleteAtRestart { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<HolderRowViewModel> Apps { get; } = [];

    public ObservableCollection<HolderRowViewModel> Services { get; } = [];

    public bool IsNothingChosen
    {
        get
        {
            return State == UnlockPageState.NothingChosen;
        }
    }

    public bool IsChecking
    {
        get
        {
            return State == UnlockPageState.Checking;
        }
    }

    public bool IsNothingHolding
    {
        get
        {
            return State == UnlockPageState.NothingHolding;
        }
    }

    public bool IsHeld
    {
        get
        {
            return State == UnlockPageState.Held;
        }
    }

    public bool IsRefused
    {
        get
        {
            return State == UnlockPageState.Refused;
        }
    }

    public bool ShowsDeleteCard
    {
        get
        {
            return State is UnlockPageState.NothingHolding or UnlockPageState.Held or UnlockPageState.Incomplete;
        }
    }

    public bool HasMessage
    {
        get
        {
            return MessageText.Length > 0;
        }
    }

    public bool HasDoneMessage
    {
        get
        {
            return DoneText.Length > 0;
        }
    }
    #endregion

    public UnlockViewModel(UnlockManager manager, IFolderPicker picker, IDialogService dialogs, ILocalizedStrings strings)
    {
        this.manager = manager;
        this.picker = picker;
        this.dialogs = dialogs;
        formatter = new DisplayFormatter(strings);
    }

    #region Public Methods
    /// <summary>
    /// Lists what holds the path and shows the matching state. The processes listed before
    /// are released first.
    /// </summary>
    public async Task InspectAsync(string path)
    {
        PathText = path;
        MessageText = string.Empty;
        ReleaseInspection();

        if (string.IsNullOrWhiteSpace(path))
        {
            State = UnlockPageState.NothingChosen;
            return;
        }

        State = UnlockPageState.Checking;
        UnlockInspection result;

        try
        {
            result = await Task.Run(() => manager.InspectAsync(path.Trim().Trim('"'), CancellationToken.None));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Whatever went wrong, the page says so instead of checking for ever.
            DeleteTitle = formatter.Format(StringKeys.UnlockDeleteTitle, Path.GetFileName(Path.TrimEndingDirectorySeparator(path.Trim().Trim('"'))));
            DeleteDetail = formatter.GetString(StringKeys.UnlockDeleteDetail);
            IncompleteText = formatter.GetString(StringKeys.UnlockFailedText);
            ShowsIncomplete = true;
            CanDelete = true;
            CanDeleteAtRestart = false;
            State = UnlockPageState.Incomplete;
            return;
        }

        inspection = result;
        Show(result);
    }

    public void Dispose()
    {
        ReleaseInspection();
    }
    #endregion

    #region Private Methods
    private void Show(UnlockInspection result)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(result.Path));

        if (result.Refusal != null)
        {
            RefusalTitle = formatter.GetString(result.Refusal.Reason == UnlockRefusalReason.NotFound ? StringKeys.UnlockNotFoundTitle : result.IsFolder ? StringKeys.UnlockRefusedTitleFolder : StringKeys.UnlockRefusedTitle);
            RefusalText = formatter.GetString(pathRefusalKeys.GetValueOrDefault(result.Refusal.Reason, StringKeys.UnlockRefusedProtectedFolder));
            State = UnlockPageState.Refused;
            return;
        }

        IncompleteText = result.SearchStatus == HolderSearchStatus.Failed
            ? formatter.GetString(StringKeys.UnlockFailedText)
            : formatter.GetString(result.IsFolder ? StringKeys.UnlockIncompleteTextFolder : StringKeys.UnlockIncompleteText);
        ShowsIncomplete = result.SearchStatus != HolderSearchStatus.Complete;
        string processFormat = formatter.GetString(StringKeys.UnlockProcess);
        List<HolderRowViewModel> holders = result.Holders.Select(holder => new HolderRowViewModel(holder, string.Format(System.Globalization.CultureInfo.CurrentCulture, processFormat, holder.ProcessId), KindText(holder.Kind)) { CloseAppCommand = CloseAppCommand, EndProcessCommand = EndProcessCommand, StopServiceCommand = StopServiceCommand }).ToList();
        Apps.Clear();
        Services.Clear();

        foreach (HolderRowViewModel row in holders.Where(row => !row.IsService))
            Apps.Add(row);

        foreach (HolderRowViewModel row in holders.Where(row => row.IsService))
            Services.Add(row);

        HasApps = Apps.Count > 0;
        HasServices = Services.Count > 0;
        AppsDetail = result.IsFolder
            ? formatter.FormatCount(Apps.Count, StringKeys.UnlockAppsHoldingFolderOne, StringKeys.UnlockAppsHoldingFolder)
            : formatter.FormatCount(Apps.Count, StringKeys.UnlockAppsHoldingFileOne, StringKeys.UnlockAppsHoldingFile);
        DeleteTitle = formatter.Format(StringKeys.UnlockDeleteTitle, name);
        bool held = holders.Count > 0;
        CanDelete = !held;
        CanDeleteAtRestart = held && manager.CanDeleteAtRestart;

        if (!held)
        {
            NothingHoldingTitle = formatter.GetString(result.IsFolder ? StringKeys.UnlockNothingHoldingFolder : StringKeys.UnlockNothingHoldingFile);
            DeleteDetail = formatter.GetString(StringKeys.UnlockDeleteDetail);
            State = ShowsIncomplete ? UnlockPageState.Incomplete : UnlockPageState.NothingHolding;
            return;
        }

        DeleteDetail = formatter.GetString(manager.CanDeleteAtRestart ? StringKeys.UnlockDeleteHeldDetail : StringKeys.UnlockDeleteHeldNotInstalledDetail);
        State = UnlockPageState.Held;
    }

    private string KindText(HolderKind kind)
    {
        return formatter.GetString(kind switch
        {
            HolderKind.App => StringKeys.UnlockKindApp,
            HolderKind.Service => StringKeys.UnlockKindService,
            _ => StringKeys.UnlockKindBackgroundProcess
        });
    }

    private void ReleaseInspection()
    {
        ShowsIncomplete = false;
        Apps.Clear();
        Services.Clear();
        HasApps = false;
        HasServices = false;
        inspection?.Dispose();
        inspection = null;
    }

    /// <summary>
    /// Shows why an action did not happen, and lists the holders again so the page shows
    /// what is true now.
    /// </summary>
    private async Task AfterActionAsync(UnlockOutcome outcome, string name)
    {
        if (outcome.Result == UnlockActionResult.Refused && outcome.Refusal != null)
        {
            MessageText = processRefusalKeys.TryGetValue(outcome.Refusal.Reason, out string? key)
                ? formatter.Format(key, name)
                : formatter.GetString(pathRefusalKeys.GetValueOrDefault(outcome.Refusal.Reason, StringKeys.UnlockRefusedProtectedFolder));
        }
        else if (outcome.Result == UnlockActionResult.StillRunning)
        {
            MessageText = formatter.Format(StringKeys.UnlockStillRunning, name);
        }
        else if (outcome.Result == UnlockActionResult.NoRecycleBin)
        {
            MessageText = formatter.Format(StringKeys.UnlockNoRecycleBin, name);
        }
        else if (outcome.Result == UnlockActionResult.NoRights)
        {
            MessageText = formatter.Format(StringKeys.UnlockNoRecycleRights, name);
        }
        else if (outcome.Result == UnlockActionResult.Failed)
        {
            // Windows doesn't always say why; the message never ends on an empty reason.
            MessageText = string.IsNullOrWhiteSpace(outcome.Detail) ? formatter.Format(StringKeys.UnlockActionFailedNoReason, name) : formatter.Format(StringKeys.UnlockActionFailed, name, outcome.Detail);
        }

        string message = MessageText;
        await InspectAsync(PathText);
        MessageText = message;
    }

    [RelayCommand]
    private async Task BrowseFileAsync()
    {
        string? path = await picker.PickFileAsync();

        if (path != null)
            await InspectAsync(path);
    }

    [RelayCommand]
    private async Task BrowseFolderAsync()
    {
        string? path = await picker.PickFolderAsync();

        if (path != null)
            await InspectAsync(path);
    }

    [RelayCommand]
    private Task CheckAsync()
    {
        DoneText = string.Empty;
        return InspectAsync(PathText);
    }

    [RelayCommand]
    private async Task CloseAppAsync(HolderRowViewModel row)
    {
        IsBusy = true;
        MessageText = string.Empty;
        UnlockOutcome outcome = await manager.CloseAppAsync(row.Holder, CancellationToken.None);
        IsBusy = false;
        await AfterActionAsync(outcome, row.Name);
    }

    [RelayCommand]
    private async Task EndProcessAsync(HolderRowViewModel row)
    {
        string message = formatter.Format(row.CanCloseApp ? StringKeys.UnlockEndMessageApp : StringKeys.UnlockEndMessage, row.Name, row.ProcessNumber);
        bool confirmed = await dialogs.ConfirmAgainstAdviceAsync(formatter.Format(StringKeys.UnlockEndTitle, row.Name), message, formatter.GetString(StringKeys.UnlockEndConfirm), formatter.GetString(StringKeys.UnlockCancel));

        if (!confirmed)
            return;

        IsBusy = true;
        MessageText = string.Empty;
        UnlockOutcome outcome = await manager.EndProcessAsync(row.Holder, CancellationToken.None);
        IsBusy = false;
        await AfterActionAsync(outcome, row.Name);
    }

    [RelayCommand]
    private async Task StopServiceAsync(HolderRowViewModel row)
    {
        bool confirmed = await dialogs.ConfirmAsync(formatter.Format(StringKeys.UnlockStopTitle, row.Name), formatter.Format(StringKeys.UnlockStopMessage, row.Name), formatter.GetString(StringKeys.UnlockStopConfirm), formatter.GetString(StringKeys.UnlockCancel));

        if (!confirmed)
            return;

        IsBusy = true;
        MessageText = string.Empty;
        UnlockOutcome outcome = await manager.StopServiceAsync(row.Holder, CancellationToken.None);
        IsBusy = false;
        await AfterActionAsync(outcome, row.Name);
    }

    /// <summary>
    /// Moves the item to the signed-in user's Recycle Bin. It can be restored from there, so
    /// there is no confirmation.
    /// </summary>
    [RelayCommand]
    private async Task MoveToRecycleBinAsync()
    {
        string path = PathText;
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        IsBusy = true;
        MessageText = string.Empty;
        ReleaseInspection();
        UnlockOutcome outcome = await Task.Run(() => manager.MoveToRecycleBinAsync(path, CancellationToken.None));
        IsBusy = false;

        if (outcome.Result == UnlockActionResult.Done)
        {
            DoneText = formatter.Format(StringKeys.UnlockRecycled, name);
            PathText = string.Empty;
            State = UnlockPageState.NothingChosen;
            return;
        }

        await AfterActionAsync(outcome, name);
    }

    /// <summary>
    /// Deletes the item for good with the cleaner's deleter, after a confirmation.
    /// </summary>
    [RelayCommand]
    private async Task DeletePermanentlyAsync()
    {
        string path = PathText;
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        bool confirmed = await dialogs.ConfirmAsync(formatter.Format(StringKeys.UnlockDeleteConfirmTitle, name), formatter.Format(StringKeys.UnlockDeleteConfirmMessage, name), formatter.GetString(StringKeys.UnlockDeleteConfirm), formatter.GetString(StringKeys.UnlockCancel));

        if (!confirmed)
            return;

        IsBusy = true;
        MessageText = string.Empty;
        ReleaseInspection();
        UnlockOutcome outcome = await Task.Run(() => manager.Delete(path));
        IsBusy = false;

        if (outcome.Result == UnlockActionResult.Done)
        {
            DoneText = formatter.Format(StringKeys.UnlockDeleted, name);
            PathText = string.Empty;
            State = UnlockPageState.NothingChosen;
            return;
        }

        await AfterActionAsync(outcome, name);
    }

    [RelayCommand]
    private async Task DeleteAtRestartAsync()
    {
        string path = PathText;
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        bool confirmed = await dialogs.ConfirmAsync(formatter.Format(StringKeys.UnlockRestartConfirmTitle, name), formatter.Format(StringKeys.UnlockRestartConfirmMessage, name), formatter.GetString(StringKeys.UnlockRestartConfirm), formatter.GetString(StringKeys.UnlockCancel));

        if (!confirmed)
            return;

        UnlockOutcome outcome = manager.DeleteAtRestart(path);

        if (outcome.Result == UnlockActionResult.Done)
        {
            ReleaseInspection();
            DoneText = formatter.Format(StringKeys.UnlockScheduled, name);
            PathText = string.Empty;
            State = UnlockPageState.NothingChosen;
            return;
        }

        await AfterActionAsync(outcome, name);
    }
    #endregion
}
