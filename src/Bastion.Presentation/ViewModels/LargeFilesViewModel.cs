using System.Collections.ObjectModel;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Large files, inside Clean: the biggest files and folders on the chosen drives, found with
/// the signed-in person's own rights, filtered by size and by when they were last changed.
///
/// Each row opens its folder, or moves it to the Recycle Bin or to another drive. A game's
/// folder is never moved: the dialog says how its launcher moves it. Last-access times are
/// never used; "Last used" is when anything in it was last created or written.
/// </summary>
public sealed partial class LargeFilesViewModel : ObservableObject
{
    #region Constants
    public const int MaxRows = 100;
    private const long Megabyte = 1024L * 1024;
    private const long Gigabyte = 1024L * Megabyte;
    private const long ScanMinimum = 100 * Megabyte;
    private const int DefaultSizeIndex = 2;
    private const int DaysPerMonth = 30;
    private const int MonthsPerYear = 12;
    private const int RecentDays = 45;
    private const string SteamSource = "Steam";
    private const string EpicSource = "Epic Games";
    private const string XboxSource = "Xbox";
    private const string SteamLink = "steam://open/main";
    #endregion

    #region Static Fields
    private static readonly long[] sizes = [ScanMinimum, 500 * Megabyte, Gigabyte, 5 * Gigabyte, 10 * Gigabyte];

    private static readonly string[] sizeKeys = [StringKeys.LargeFilesSize100MB, StringKeys.LargeFilesSize500MB, StringKeys.LargeFilesSize1GB, StringKeys.LargeFilesSize5GB, StringKeys.LargeFilesSize10GB];

    private static readonly int[] ageDays = [0, 91, 182, 365, 730];

    private static readonly string[] ageKeys = [StringKeys.LargeFilesAgeAny, StringKeys.LargeFilesAge3Months, StringKeys.LargeFilesAge6Months, StringKeys.LargeFilesAge1Year, StringKeys.LargeFilesAge2Years];

    private static readonly Dictionary<string, string> typeKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".zip"] = StringKeys.LargeFilesTypeArchive,
        [".7z"] = StringKeys.LargeFilesTypeArchive,
        [".rar"] = StringKeys.LargeFilesTypeArchive,
        [".tar"] = StringKeys.LargeFilesTypeArchive,
        [".gz"] = StringKeys.LargeFilesTypeArchive,
        [".cab"] = StringKeys.LargeFilesTypeArchive,
        [".iso"] = StringKeys.LargeFilesTypeDiscImage,
        [".img"] = StringKeys.LargeFilesTypeDiscImage,
        [".mp4"] = StringKeys.LargeFilesTypeVideo,
        [".mkv"] = StringKeys.LargeFilesTypeVideo,
        [".mov"] = StringKeys.LargeFilesTypeVideo,
        [".avi"] = StringKeys.LargeFilesTypeVideo,
        [".wmv"] = StringKeys.LargeFilesTypeVideo,
        [".webm"] = StringKeys.LargeFilesTypeVideo,
        [".wav"] = StringKeys.LargeFilesTypeAudio,
        [".flac"] = StringKeys.LargeFilesTypeAudio,
        [".mp3"] = StringKeys.LargeFilesTypeAudio,
        [".vhdx"] = StringKeys.LargeFilesTypeVirtualDisk,
        [".vhd"] = StringKeys.LargeFilesTypeVirtualDisk,
        [".vmdk"] = StringKeys.LargeFilesTypeVirtualDisk,
        [".msi"] = StringKeys.LargeFilesTypeInstaller,
        [".exe"] = StringKeys.LargeFilesTypeInstaller,
        [".msix"] = StringKeys.LargeFilesTypeInstaller,
        [".bak"] = StringKeys.LargeFilesTypeBackup,
        [".mdf"] = StringKeys.LargeFilesTypeDatabase,
        [".ldf"] = StringKeys.LargeFilesTypeDatabase,
        [".db"] = StringKeys.LargeFilesTypeDatabase,
        [".sqlite"] = StringKeys.LargeFilesTypeDatabase
    };
    #endregion

    #region Fields
    private readonly ILargeFileScanner scanner;
    private readonly LargeFileActions actions;
    private readonly IDriveSummaryProvider driveProvider;
    private readonly IDialogService dialogs;
    private readonly IShellLauncher shell;
    private readonly DisplayFormatter formatter;
    private readonly TimeProvider timeProvider;
    private readonly List<LargeFileItem> found = [];
    private LargeFileReport? report;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotScanned), nameof(HasResults), nameof(ScanText))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial int SizeIndex { get; set; } = DefaultSizeIndex;

    [ObservableProperty]
    public partial int AgeIndex { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ScanNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FooterText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string MessageText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsMessageError { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<LargeFileDriveViewModel> Drives { get; } = [];

    public ObservableCollection<LargeFileRowViewModel> Rows { get; } = [];

    public IReadOnlyList<string> SizeOptions { get; }

    public IReadOnlyList<string> AgeOptions { get; }

    public bool IsNotScanned
    {
        get
        {
            return report == null && !IsScanning;
        }
    }

    public bool HasResults
    {
        get
        {
            return report != null && !IsScanning;
        }
    }

    public bool HasMessage
    {
        get
        {
            return MessageText.Length > 0;
        }
    }

    public string ScanText
    {
        get
        {
            return formatter.GetString(report == null ? StringKeys.LargeFilesScan : StringKeys.LargeFilesScanAgain);
        }
    }

    public string NotScannedText
    {
        get
        {
            return formatter.GetString(StringKeys.LargeFilesNotScanned);
        }
    }
    #endregion

    public LargeFilesViewModel(ILargeFileScanner scanner, LargeFileActions actions, IDriveSummaryProvider driveProvider, IDialogService dialogs, IShellLauncher shell, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.scanner = scanner;
        this.actions = actions;
        this.driveProvider = driveProvider;
        this.dialogs = dialogs;
        this.shell = shell;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
        SizeOptions = sizeKeys.Select(formatter.GetString).ToList();
        AgeOptions = ageKeys.Select(formatter.GetString).ToList();

        foreach (DriveSummary drive in driveProvider.GetDrives())
            Drives.Add(new LargeFileDriveViewModel(formatter.FormatDriveName(drive.RootPath, drive.Label), drive.RootPath, true));
    }

    #region Private Methods
    [RelayCommand(IncludeCancelCommand = true, AllowConcurrentExecutions = false)]
    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        List<LargeFileDriveViewModel> chosen = Drives.Where(drive => drive.IsSelected).ToList();
        MessageText = string.Empty;

        if (chosen.Count == 0)
        {
            ShowMessage(formatter.GetString(StringKeys.LargeFilesNoDrive), true);
            return;
        }

        string names = JoinNames(chosen.Select(drive => drive.Name).ToList());
        ProgressText = formatter.Format(StringKeys.LargeFilesScanningStart, names);
        IsScanning = true;

        try
        {
            Progress<DiskMapProgress> progress = new Progress<DiskMapProgress>(update => ProgressText = formatter.Format(StringKeys.LargeFilesScanning, names, DisplayFormatter.FormatNumber(update.FoldersScanned)));
            LargeFileReport result = await scanner.ScanAsync(new LargeFileRequest { DriveRoots = chosen.Select(drive => drive.RootPath).ToList(), MinimumSize = ScanMinimum }, progress, cancellationToken);
            report = result;
            found.Clear();
            found.AddRange(result.Items);
            string note = formatter.Format(StringKeys.LargeFilesScanNote, names, DisplayFormatter.FormatTime(result.ScannedAt));

            if (result.UnreadableFolderCount > 0)
                note = $"{note} {formatter.FormatPlural(result.UnreadableFolderCount, StringKeys.LargeFilesUnreadableOne, StringKeys.LargeFilesUnreadable, DisplayFormatter.FormatNumber(result.UnreadableFolderCount))}";

            ScanNote = note;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidOperationException)
        {
            ShowMessage(exception.Message, true);
        }
        finally
        {
            IsScanning = false;
        }

        ShowRows();
    }

    /// <summary>
    /// The rows that pass the size and age filters, biggest first, at most <see cref="MaxRows"/>.
    /// </summary>
    private void ShowRows()
    {
        Rows.Clear();

        if (report == null)
            return;

        long minimum = sizes[Math.Clamp(SizeIndex, 0, sizes.Length - 1)];
        int days = ageDays[Math.Clamp(AgeIndex, 0, ageDays.Length - 1)];
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<LargeFileItem> matching = found
            .Where(item => item.SizeOnDisk >= minimum)
            .Where(item => days == 0 || (item.LastChanged != null && item.LastChanged.Value <= now.AddDays(-days)))
            .OrderByDescending(item => item.SizeOnDisk)
            .ThenBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (LargeFileItem item in matching.Take(MaxRows))
            Rows.Add(new LargeFileRowViewModel(item, DescribeType(item), formatter.FormatTotalSize(item.SizeOnDisk), DescribeLastUsed(item.LastChanged, now), OpenFolder, RecycleAsync, MoveAsync));

        string sizeText = SizeOptions[Math.Clamp(SizeIndex, 0, SizeOptions.Count - 1)];

        if (matching.Count == 0)
            FooterText = formatter.Format(StringKeys.LargeFilesNone, sizeText);
        else if (matching.Count > MaxRows)
            FooterText = formatter.Format(StringKeys.LargeFilesFooter, DisplayFormatter.FormatNumber(MaxRows), DisplayFormatter.FormatNumber(matching.Count), sizeText);
        else
            FooterText = formatter.FormatPlural(matching.Count, StringKeys.LargeFilesFooterAllOne, StringKeys.LargeFilesFooterAll, DisplayFormatter.FormatNumber(matching.Count), sizeText);
    }

    private void OpenFolder(LargeFileRowViewModel row)
    {
        shell.ShowInFolder(row.Item.Path);
    }

    private async Task RecycleAsync(LargeFileRowViewModel row)
    {
        MessageText = string.Empty;
        string title = formatter.Format(StringKeys.LargeFilesRecycleTitle, row.Name);
        string message = formatter.Format(StringKeys.LargeFilesRecycleMessage, row.SizeText);

        if (!await dialogs.ConfirmAsync(title, message, formatter.GetString(StringKeys.LargeFilesRecycleConfirm), formatter.GetString(StringKeys.LargeFilesCancel)))
            return;

        LargeFileRecycleResult result = await actions.RecycleAsync(row.Item, CancellationToken.None);

        switch (result)
        {
            case LargeFileRecycleResult.Moved:
                found.Remove(row.Item);
                ShowRows();
                ShowMessage(formatter.Format(StringKeys.LargeFilesRecycled, row.Name, row.SizeText), false);
                break;
            case LargeFileRecycleResult.NoRecycleBin:
                ShowMessage(formatter.Format(StringKeys.LargeFilesNoRecycleBin, row.Name), true);
                break;
            case LargeFileRecycleResult.NoRights:
                ShowMessage(formatter.Format(StringKeys.LargeFilesNoRights, row.Name), true);
                break;
            case LargeFileRecycleResult.Refused:
                ShowMessage(formatter.Format(StringKeys.LargeFilesRefused, row.Name), true);
                break;
            default:
                ShowMessage(formatter.Format(StringKeys.LargeFilesRecycleFailed, row.Name), true);
                break;
        }
    }

    private async Task MoveAsync(LargeFileRowViewModel row)
    {
        MessageText = string.Empty;
        InstalledGame? game = actions.FindGame(row.Item.Path);

        if (game != null || row.Item.GameName != null)
        {
            await ShowGameAsync(game?.Name ?? row.Item.GameName ?? row.Name, game?.Source ?? row.Item.GameSource ?? string.Empty);
            return;
        }

        MoveDialogViewModel move = new MoveDialogViewModel(actions, row.Item, driveProvider.GetDrives(), formatter, shell);
        await dialogs.ShowMoveAsync(move);

        if (move.Result != null && (move.Result.Outcome == MoveOutcome.Moved || move.Result.Outcome == MoveOutcome.OriginalsLeft))
        {
            found.Remove(row.Item);
            ShowRows();
        }
    }

    /// <summary>
    /// A game is moved by its launcher, never by Bastion: the dialog says how, and opens the
    /// launcher when Bastion knows how to.
    /// </summary>
    private async Task ShowGameAsync(string gameName, string source)
    {
        string launcher = source.Length > 0 ? source : gameName;
        string title = formatter.Format(StringKeys.LargeFilesGameTitle, gameName, launcher);
        string steps = source switch
        {
            SteamSource => formatter.GetString(StringKeys.LargeFilesGameStepsSteam),
            EpicSource => formatter.GetString(StringKeys.LargeFilesGameStepsEpic),
            XboxSource => formatter.GetString(StringKeys.LargeFilesGameStepsXbox),
            _ => formatter.Format(StringKeys.LargeFilesGameStepsOther, launcher)
        };
        string message = $"{formatter.Format(StringKeys.LargeFilesGameBody, launcher)}{Environment.NewLine}{Environment.NewLine}{steps}";
        string close = formatter.GetString(StringKeys.LargeFilesGameClose);

        if (!string.Equals(source, SteamSource, StringComparison.Ordinal))
        {
            await dialogs.ShowMessageAsync(title, message, close);
            return;
        }

        if (await dialogs.ConfirmAsync(title, message, formatter.Format(StringKeys.LargeFilesGameOpen, source), close))
            shell.OpenAppLink(SteamLink);
    }

    private void ShowMessage(string text, bool isError)
    {
        IsMessageError = isError;
        MessageText = text;
    }

    private string JoinNames(List<string> names)
    {
        if (names.Count == 1)
            return names[0];

        return string.Join(formatter.GetString(StringKeys.CleanListSeparator), names.Take(names.Count - 1)) + formatter.GetString(StringKeys.CleanListLastSeparator) + names[^1];
    }

    private string DescribeType(LargeFileItem item)
    {
        if (item.GameName != null)
            return formatter.Format(StringKeys.LargeFilesTypeGame, item.GameSource ?? item.GameName);

        if (item.IsFolder)
            return formatter.FormatPlural(item.FileCount, StringKeys.LargeFilesTypeFolderOne, StringKeys.LargeFilesTypeFolder, DisplayFormatter.FormatNumber(item.FileCount));

        string extension = Path.GetExtension(item.Path);

        if (typeKeys.TryGetValue(extension, out string? key))
            return formatter.GetString(key);

        return extension.Length > 1 ? formatter.Format(StringKeys.LargeFilesTypeFile, extension[1..].ToUpperInvariant()) : formatter.GetString(StringKeys.LargeFilesTypeNoExtension);
    }

    /// <summary>
    /// "Today", "2 days ago", "9 months ago", "1 year ago", "14 months ago", "3 years ago".
    /// </summary>
    private string DescribeLastUsed(DateTimeOffset? lastChanged, DateTimeOffset now)
    {
        if (lastChanged == null)
            return formatter.GetString(StringKeys.LargeFilesLastUsedUnknown);

        int days = Math.Max(0, (int)(now - lastChanged.Value).TotalDays);

        if (days < 1)
            return formatter.GetString(StringKeys.LargeFilesToday);

        if (days < 2)
            return formatter.GetString(StringKeys.LargeFilesYesterday);

        if (days < RecentDays)
            return formatter.Format(StringKeys.LargeFilesDaysAgo, DisplayFormatter.FormatNumber(days));

        int months = days / DaysPerMonth;

        if (months == MonthsPerYear)
            return formatter.GetString(StringKeys.LargeFilesYearAgo);

        if (months < 2 * MonthsPerYear)
            return formatter.FormatPlural(months, StringKeys.LargeFilesMonthsAgoOne, StringKeys.LargeFilesMonthsAgo, DisplayFormatter.FormatNumber(months));

        return formatter.Format(StringKeys.LargeFilesYearsAgo, DisplayFormatter.FormatNumber(months / MonthsPerYear));
    }

    private bool CanScan()
    {
        return !IsScanning;
    }
    #endregion

    #region Partial Methods
    partial void OnSizeIndexChanged(int value)
    {
        ShowRows();
    }

    partial void OnAgeIndexChanged(int value)
    {
        ShowRows();
    }
    #endregion
}
