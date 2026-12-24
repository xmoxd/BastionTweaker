using System.Collections.ObjectModel;
using System.Diagnostics;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The "Move to another drive" dialog.
///
/// Flow: choose the destination drive, which shows where the item goes and whether there is
/// room for it; Move copies, checks and then deletes the original, with progress and Cancel;
/// the result says what happened. A cancelled or failed move leaves the original untouched
/// and removes the partial copy, and the dialog says so.
/// </summary>
public sealed partial class MoveDialogViewModel : ObservableObject
{
    #region Constants
    private const double FullProgress = 100;
    private const long MinimumMargin = 256L * 1024 * 1024;
    private const int MarginDivisor = 100;
    #endregion

    #region Fields
    private readonly LargeFileActions actions;
    private readonly LargeFileItem item;
    private readonly List<DriveSummary> destinations;
    private readonly DisplayFormatter formatter;
    private readonly IShellLauncher shell;
    private readonly string name;
    private readonly string sourceDriveName;
    private readonly Stopwatch elapsed = new Stopwatch();
    private Action? cancelMove;
    private string newFolder = string.Empty;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChoosing), nameof(IsMoving), nameof(IsFinished), nameof(PrimaryText), nameof(CloseText), nameof(HasPrimary))]
    public partial MovePhase Phase { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPrimary), nameof(HasNotEnoughSpace))]
    public partial int DestinationIndex { get; set; } = -1;

    [ObservableProperty]
    public partial string GoesToText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SpaceText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPrimary), nameof(HasNotEnoughSpace))]
    public partial bool HasEnoughSpace { get; set; }

    [ObservableProperty]
    public partial string StepText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial bool IsProgressIndeterminate { get; set; } = true;

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TimeLeftText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSuccess { get; set; }

    [ObservableProperty]
    public partial string ResultNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasNowIn { get; set; }

    [ObservableProperty]
    public partial string NowInText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public string MovingText { get; }

    public string FromText
    {
        get
        {
            return item.Path;
        }
    }

    public IReadOnlyList<string> DriveOptions { get; }

    public string CancelNote { get; }

    /// <summary>
    /// The result's lines, each shown with a tick: what was checked, what was removed or kept.
    /// </summary>
    public ObservableCollection<MoveResultLine> ResultLines { get; } = [];

    /// <summary>
    /// True when a drive is chosen and it has too little room.
    /// </summary>
    public bool HasNotEnoughSpace
    {
        get
        {
            return DestinationIndex >= 0 && !HasEnoughSpace;
        }
    }

    public bool IsChoosing
    {
        get
        {
            return Phase == MovePhase.Choose;
        }
    }

    public bool IsMoving
    {
        get
        {
            return Phase == MovePhase.Moving;
        }
    }

    public bool IsFinished
    {
        get
        {
            return Phase == MovePhase.Finished;
        }
    }

    /// <summary>
    /// "Move" while choosing, "Open new folder" after a move; none otherwise.
    /// </summary>
    public string PrimaryText
    {
        get
        {
            if (Phase == MovePhase.Choose)
                return formatter.GetString(StringKeys.MoveDialogMove);

            return Phase == MovePhase.Finished && newFolder.Length > 0 ? formatter.GetString(StringKeys.MoveDialogOpenNewFolder) : string.Empty;
        }
    }

    public bool HasPrimary
    {
        get
        {
            if (Phase == MovePhase.Choose)
                return DestinationIndex >= 0 && HasEnoughSpace;

            return Phase == MovePhase.Finished && newFolder.Length > 0;
        }
    }

    /// <summary>
    /// "Cancel" while choosing or moving, "Close" after.
    /// </summary>
    public string CloseText
    {
        get
        {
            return formatter.GetString(Phase == MovePhase.Finished ? StringKeys.MoveDialogClose : StringKeys.MoveDialogCancel);
        }
    }

    public MoveResult? Result { get; private set; }

    /// <summary>
    /// What the copy needs: the files' own size, which is what the destination receives.
    /// </summary>
    private long Needed
    {
        get
        {
            return item.LogicalSize > 0 ? item.LogicalSize : item.SizeOnDisk;
        }
    }
    #endregion

    public MoveDialogViewModel(LargeFileActions actions, LargeFileItem item, IReadOnlyList<DriveSummary> drives, DisplayFormatter formatter, IShellLauncher shell)
    {
        this.actions = actions;
        this.item = item;
        this.formatter = formatter;
        this.shell = shell;
        name = Path.GetFileName(Path.TrimEndingDirectorySeparator(item.Path));
        string sourceRoot = Path.GetPathRoot(item.Path) ?? string.Empty;
        DriveSummary? sourceDrive = drives.FirstOrDefault(drive => string.Equals(drive.RootPath, sourceRoot, StringComparison.OrdinalIgnoreCase));
        sourceDriveName = sourceDrive != null ? formatter.FormatDriveName(sourceDrive.RootPath, sourceDrive.Label) : sourceRoot;
        destinations = drives.Where(drive => !string.Equals(drive.RootPath, sourceRoot, StringComparison.OrdinalIgnoreCase)).ToList();
        DriveOptions = destinations.Select(drive => formatter.Format(StringKeys.MoveDialogDriveOption, formatter.FormatDriveName(drive.RootPath, drive.Label), formatter.FormatWholeSize(drive.FreeSpace))).ToList();
        string size = formatter.FormatTotalSize(Needed);
        MovingText = item.IsFolder ? formatter.Format(StringKeys.MoveDialogMovingFolder, name, size, formatter.FormatPlural(item.FileCount, StringKeys.MoveDialogFilesOne, StringKeys.MoveDialogFiles, DisplayFormatter.FormatNumber(item.FileCount))) : formatter.Format(StringKeys.MoveDialogMovingFile, name, size);
        CancelNote = formatter.Format(StringKeys.MoveDialogCancelNote, name, sourceDriveName);
        Title = formatter.Format(StringKeys.MoveDialogTitle, name);

        if (destinations.Count == 0)
        {
            SpaceText = formatter.GetString(StringKeys.MoveDialogNoOtherDrive);
            return;
        }

        // The drive with the most room comes first.
        DestinationIndex = destinations.Select((drive, index) => (drive, index)).MaxBy(pair => pair.drive.FreeSpace).index;
    }

    #region Public Methods
    /// <summary>
    /// The dialog's primary button: Move starts the move and keeps the dialog open; after a
    /// move, Open new folder shows it and closes the dialog. Returns true when the dialog
    /// should close.
    /// </summary>
    public async Task<bool> PressPrimaryAsync()
    {
        if (Phase == MovePhase.Finished)
        {
            if (newFolder.Length > 0)
                shell.ShowInFolder(newFolder);

            return true;
        }

        if (Phase != MovePhase.Choose || !HasPrimary)
            return false;

        await MoveAsync();
        return false;
    }

    /// <summary>
    /// The close button: while moving it cancels the move and keeps the dialog open until the
    /// partial copy is removed. Returns true when the dialog should close.
    /// </summary>
    public bool PressClose()
    {
        if (Phase != MovePhase.Moving)
            return true;

        cancelMove?.Invoke();
        return false;
    }
    #endregion

    #region Private Methods
    private async Task MoveAsync()
    {
        DriveSummary drive = destinations[DestinationIndex];
        string folder = actions.GetDestinationFolder(item.Path, drive.RootPath);
        Title = formatter.Format(StringKeys.MoveDialogMovingTitle, name);
        StepText = formatter.GetString(StringKeys.MoveDialogStarting);
        IsProgressIndeterminate = true;
        Phase = MovePhase.Moving;
        using CancellationTokenSource cancel = new CancellationTokenSource();
        cancelMove = cancel.Cancel;
        elapsed.Restart();
        MoveResult result;

        try
        {
            result = await actions.MoveAsync(item.Path, folder, new Progress<MoveProgress>(OnProgress), cancel.Token);
        }
        finally
        {
            elapsed.Stop();
            cancelMove = null;
        }

        ShowResult(result, drive);
    }

    private void ShowResult(MoveResult result, DriveSummary drive)
    {
        Result = result;
        string driveName = formatter.FormatDriveName(drive.RootPath, drive.Label);
        string parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(item.Path)) ?? item.Path;
        ResultLines.Clear();

        switch (result.Outcome)
        {
            case MoveOutcome.Moved:
                IsSuccess = true;
                Title = formatter.Format(StringKeys.MoveDialogMovedTitle, name);
                ResultLines.Add(new MoveResultLine(formatter.FormatPlural(result.FileCount, StringKeys.MoveDialogMovedCopiedOne, StringKeys.MoveDialogMovedCopied, DisplayFormatter.FormatNumber(result.FileCount)), false));
                ResultLines.Add(new MoveResultLine(formatter.Format(StringKeys.MoveDialogMovedFreed, sourceDriveName, formatter.FormatTotalSize(item.SizeOnDisk)), false));
                ShowNowIn(result.DestinationPath);
                ResultNote = formatter.GetString(StringKeys.MoveDialogSavedInHistory);
                break;
            case MoveOutcome.OriginalsLeft:
                IsSuccess = false;
                Title = formatter.Format(StringKeys.MoveDialogLeftTitle, name);
                ResultLines.Add(new MoveResultLine(formatter.Format(StringKeys.MoveDialogLeftBody, result.ProblemPath ?? item.Path), true));
                ShowNowIn(result.DestinationPath);
                ResultNote = formatter.GetString(StringKeys.MoveDialogSavedInHistory);
                break;
            case MoveOutcome.Cancelled:
                IsSuccess = false;
                Title = formatter.GetString(StringKeys.MoveDialogCancelledTitle);
                ResultLines.Add(new MoveResultLine(formatter.Format(StringKeys.MoveDialogStillThere, name, parent), false));
                ResultLines.Add(new MoveResultLine(formatter.Format(StringKeys.MoveDialogCopyRemoved, driveName), false));
                ResultNote = formatter.GetString(StringKeys.MoveDialogStopsTheSameWay);
                break;
            case MoveOutcome.Failed:
                IsSuccess = false;
                Title = formatter.GetString(StringKeys.MoveDialogFailedTitle);
                ResultLines.Add(new MoveResultLine(result.ProblemPath != null ? formatter.Format(StringKeys.MoveDialogFailedFile, result.ProblemPath, result.Detail ?? string.Empty) : formatter.Format(StringKeys.MoveDialogFailedOther, result.Detail ?? string.Empty), true));
                ResultLines.Add(new MoveResultLine(formatter.Format(StringKeys.MoveDialogStillThere, name, parent), false));
                ResultLines.Add(new MoveResultLine(formatter.Format(StringKeys.MoveDialogCopyRemoved, driveName), false));
                ResultNote = string.Empty;
                break;
            default:
                IsSuccess = false;
                Title = formatter.Format(StringKeys.MoveDialogRefusedTitle, name);
                ResultLines.Add(new MoveResultLine(DescribeRefusal(result), true));
                ResultNote = formatter.GetString(StringKeys.MoveDialogNothingChanged);
                break;
        }

        Phase = MovePhase.Finished;
    }

    private void ShowNowIn(string destinationPath)
    {
        newFolder = destinationPath;
        NowInText = destinationPath;
        HasNowIn = true;
        OnPropertyChanged(nameof(PrimaryText));
        OnPropertyChanged(nameof(HasPrimary));
    }

    private string DescribeRefusal(MoveResult result)
    {
        string problem = result.ProblemPath ?? item.Path;

        return result.Refusal switch
        {
            MoveRefusal.SourceMissing => formatter.GetString(StringKeys.MoveDialogRefusalSourceMissing),
            MoveRefusal.SourceIsLink => formatter.GetString(StringKeys.MoveDialogRefusalSourceIsLink),
            MoveRefusal.HoldsLink => formatter.Format(StringKeys.MoveDialogRefusalHoldsLink, problem),
            MoveRefusal.CloudOnly => formatter.Format(StringKeys.MoveDialogRefusalCloudOnly, problem),
            MoveRefusal.Encrypted => formatter.Format(StringKeys.MoveDialogRefusalEncrypted, problem),
            MoveRefusal.HardLinks => formatter.Format(StringKeys.MoveDialogRefusalHardLinks, problem),
            MoveRefusal.InUse => formatter.Format(StringKeys.MoveDialogRefusalInUse, problem),
            MoveRefusal.DestinationInsideSource => formatter.GetString(StringKeys.MoveDialogRefusalDestinationInsideSource),
            MoveRefusal.DestinationExists => formatter.Format(StringKeys.MoveDialogRefusalDestinationExists, problem),
            MoveRefusal.DestinationUnavailable => formatter.Format(StringKeys.MoveDialogRefusalDestinationUnavailable, result.Detail ?? problem),
            MoveRefusal.SameDrive => formatter.GetString(StringKeys.MoveDialogRefusalSameDrive),
            MoveRefusal.NotEnoughSpace => formatter.Format(StringKeys.MoveDialogRefusalNotEnoughSpace, formatter.FormatTotalSize(result.BytesNeeded), formatter.FormatTotalSize(result.BytesFree)),
            MoveRefusal.GameFolder => formatter.GetString(StringKeys.MoveDialogRefusalGameFolder),
            MoveRefusal.NotAllowed => formatter.GetString(StringKeys.MoveDialogRefusalNotAllowed),
            MoveRefusal.AccessDenied => formatter.GetString(StringKeys.MoveDialogRefusalAccessDenied),
            MoveRefusal.TooManyFiles => formatter.GetString(StringKeys.MoveDialogRefusalTooManyFiles),
            _ => result.Detail ?? string.Empty
        };
    }

    private string FormatTimeLeft(long done, long total)
    {
        if (done <= 0 || elapsed.Elapsed.TotalSeconds < 1)
            return string.Empty;

        double seconds = elapsed.Elapsed.TotalSeconds * (total - done) / done;
        int minutes = (int)Math.Round(seconds / 60);

        if (minutes < 1)
            return formatter.GetString(StringKeys.MoveDialogUnderMinuteLeft);

        return formatter.FormatPlural(minutes, StringKeys.MoveDialogMinutesLeftOne, StringKeys.MoveDialogMinutesLeft, DisplayFormatter.FormatNumber(minutes));
    }
    #endregion

    #region Partial Methods
    partial void OnDestinationIndexChanged(int value)
    {
        if (value < 0 || value >= destinations.Count)
            return;

        DriveSummary drive = destinations[value];
        string driveName = formatter.FormatDriveName(drive.RootPath, drive.Label);
        GoesToText = Path.Join(actions.GetDestinationFolder(item.Path, drive.RootPath), name);
        HasEnoughSpace = drive.FreeSpace >= Needed + Math.Max(MinimumMargin, Needed / MarginDivisor);
        SpaceText = formatter.Format(HasEnoughSpace ? StringKeys.MoveDialogEnoughSpace : StringKeys.MoveDialogNotEnoughSpace, formatter.FormatTotalSize(Needed), driveName, formatter.FormatWholeSize(drive.FreeSpace));
    }
    #endregion

    #region Event Handlers
    private void OnProgress(MoveProgress progress)
    {
        if (Phase != MovePhase.Moving)
            return;

        IsProgressIndeterminate = false;
        string done = formatter.FormatTotalSize(progress.BytesDone);
        string total = formatter.FormatTotalSize(progress.BytesTotal);

        switch (progress.Step)
        {
            case 1:
                StepText = formatter.GetString(StringKeys.MoveDialogStep1);
                ProgressText = formatter.Format(StringKeys.MoveDialogCopied, done, total);
                break;
            case 2:
                StepText = formatter.GetString(StringKeys.MoveDialogStep2);
                ProgressText = formatter.Format(StringKeys.MoveDialogChecked, done, total);
                break;
            default:
                StepText = formatter.GetString(StringKeys.MoveDialogStep3);
                ProgressText = string.Empty;
                IsProgressIndeterminate = true;
                break;
        }

        // Copying and checking each read everything once, so the whole move is twice the size.
        long overall = progress.Step == 1 ? progress.BytesDone : progress.BytesTotal + progress.BytesDone;
        long whole = Math.Max(1, progress.BytesTotal * 2);
        ProgressValue = Math.Min(FullProgress, FullProgress * overall / whole);
        TimeLeftText = progress.Step >= 3 ? string.Empty : FormatTimeLeft(overall, whole);
    }
    #endregion
}
