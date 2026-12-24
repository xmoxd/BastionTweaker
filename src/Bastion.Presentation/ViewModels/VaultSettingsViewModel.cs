using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Vault settings: when to lock, Windows Hello, how long a copy stays on the clipboard,
/// changing the master password, backups and restore, and encrypted export and import.
/// Settings are saved as soon as they change. The dialogs on this screen are filled in
/// through the properties here and finished with the methods that return whether they
/// may close.
/// </summary>
public sealed partial class VaultSettingsViewModel : ObservableObject
{
    #region Constants
    public const string ExportExtension = ".bastionvault";
    #endregion

    #region Fields
    private readonly VaultStore store;
    private readonly VaultLock vaultLock;
    private readonly IFolderPicker files;
    private readonly IVaultPlatform platform;
    private readonly DisplayFormatter formatter;
    private readonly TimeProvider timeProvider;
    private readonly Func<VaultSettings> read;
    private readonly Action<VaultSettings> write;
    private readonly Action<PersonalAction, string> record;
    private readonly Action changed;
    private readonly List<string> restoreNames = [];
    private bool isLoading;
    private string? importPath;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial int AutoLockIndex { get; set; }

    [ObservableProperty]
    public partial bool LockWithWindows { get; set; }

    [ObservableProperty]
    public partial bool HelloEnabled { get; set; }

    [ObservableProperty]
    public partial bool IsHelloAvailable { get; set; }

    [ObservableProperty]
    public partial string HelloDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int ClipboardIndex { get; set; }

    [ObservableProperty]
    public partial string BackupDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrentPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ConfirmPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int NewStrengthLevel { get; set; }

    [ObservableProperty]
    public partial string NewStrengthText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DialogError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsWorking { get; set; }

    [ObservableProperty]
    public partial int RestoreIndex { get; set; }

    [ObservableProperty]
    public partial string ExportPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ImportPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ImportReplaces { get; set; }

    [ObservableProperty]
    public partial string ImportFileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasStatus { get; set; }
    #endregion

    #region Properties
    public IReadOnlyList<string> AutoLockChoices { get; }

    public IReadOnlyList<string> ClipboardChoices { get; }

    public ObservableCollection<string> RestoreChoices { get; } = [];

    public bool HasDialogError
    {
        get
        {
            return DialogError.Length > 0;
        }
    }
    #endregion

    public VaultSettingsViewModel(VaultStore store, VaultLock vaultLock, IFolderPicker files, IVaultPlatform platform, DisplayFormatter formatter, TimeProvider timeProvider, Func<VaultSettings> read, Action<VaultSettings> write, Action<PersonalAction, string> record, Action changed)
    {
        this.store = store;
        this.vaultLock = vaultLock;
        this.files = files;
        this.platform = platform;
        this.formatter = formatter;
        this.timeProvider = timeProvider;
        this.read = read;
        this.write = write;
        this.record = record;
        this.changed = changed;
        AutoLockChoices = [.. VaultSettings.AutoLockChoices.Select(minutes => minutes == 1 ? formatter.GetString(StringKeys.VaultAfterOneMinute) : formatter.Format(StringKeys.VaultAfterMinutes, minutes))];
        ClipboardChoices = [.. VaultSettings.ClipboardChoices.Select(seconds => formatter.Format(StringKeys.VaultAfterSeconds, seconds))];
    }

    #region Public Methods
    public async Task LoadAsync()
    {
        isLoading = true;
        VaultSettings settings = read();
        AutoLockIndex = Math.Max(0, VaultSettings.AutoLockChoices.ToList().IndexOf(settings.AutoLockMinutes));
        ClipboardIndex = Math.Max(0, VaultSettings.ClipboardChoices.ToList().IndexOf(settings.ClipboardSeconds));
        LockWithWindows = settings.LockWithWindows;
        HelloEnabled = settings.HelloEnabled;
        IsHelloAvailable = await platform.IsHelloAvailableAsync(CancellationToken.None);
        HelloDescription = formatter.GetString(IsHelloAvailable ? StringKeys.VaultHelloDescription : StringKeys.VaultHelloUnavailable);
        UpdateBackupDescription();
        HasStatus = false;
        isLoading = false;
    }

    public void ClearDialog()
    {
        CurrentPassword = string.Empty;
        NewPassword = string.Empty;
        ConfirmPassword = string.Empty;
        ExportPassword = string.Empty;
        ImportPassword = string.Empty;
        DialogError = string.Empty;
        importPath = null;
        ImportFileName = string.Empty;
        ImportReplaces = false;
    }

    /// <summary>
    /// Changes the master password. Only the key that protects the vault key is replaced,
    /// so the items are not re-encrypted and the recovery key keeps working.
    /// </summary>
    public async Task<bool> ChangePasswordAsync()
    {
        string? problem = VaultViewModel.NewPasswordProblem(NewPassword, ConfirmPassword, formatter);

        if (problem != null)
        {
            DialogError = problem;
            return false;
        }

        IsWorking = true;
        string current = CurrentPassword;
        string next = NewPassword;
        bool done = await Task.Run(() => store.ChangePassword(current, next));
        IsWorking = false;

        if (!done)
        {
            DialogError = formatter.GetString(StringKeys.VaultCurrentPasswordWrong);
            return false;
        }

        record(PersonalAction.PasswordChanged, string.Empty);
        await vaultLock.PrepareHelloAsync(CancellationToken.None);
        ClearDialog();
        ShowStatus(formatter.GetString(StringKeys.VaultPasswordChanged));
        return true;
    }

    public async Task BackUpNowAsync()
    {
        IsWorking = true;
        await Task.Run(store.BackUpNow);
        IsWorking = false;
        record(PersonalAction.BackedUp, string.Empty);
        UpdateBackupDescription();
        ShowStatus(formatter.GetString(StringKeys.VaultBackedUp));
    }

    /// <summary>
    /// Fills the restore dialog with the kept backups, newest first.
    /// </summary>
    public async Task PrepareRestoreAsync()
    {
        ClearDialog();
        RestoreChoices.Clear();
        restoreNames.Clear();
        IReadOnlyList<(VaultBackupFile File, int ItemCount)> backups = await Task.Run(store.DescribeBackups);

        foreach ((VaultBackupFile file, int count) in backups)
        {
            restoreNames.Add(file.Name);
            RestoreChoices.Add(formatter.Format(StringKeys.VaultBackupChoice, WhenText(file.SavedAt), formatter.FormatCount(count, StringKeys.VaultItemCountOne, StringKeys.VaultItemCount)));
        }

        RestoreChoices.Add(formatter.GetString(StringKeys.VaultRestoreFromExport));
        RestoreIndex = 0;
    }

    /// <summary>
    /// Restores the chosen backup. Returns true when the restore happened, or when the
    /// person chose an exported file, which continues as an import that replaces the vault.
    /// </summary>
    public async Task<bool> RestoreAsync()
    {
        if (RestoreIndex >= restoreNames.Count)
        {
            ImportReplaces = true;
            return await ChooseImportFileAsync();
        }

        string name = restoreNames[RestoreIndex];
        string when = RestoreChoices[RestoreIndex];
        IsWorking = true;

        try
        {
            await Task.Run(() => store.Restore(name));
        }
        catch (VaultFormatException)
        {
            IsWorking = false;
            DialogError = formatter.GetString(StringKeys.VaultBackupDamaged);
            return false;
        }

        IsWorking = false;
        record(PersonalAction.Restored, when);
        UpdateBackupDescription();
        changed();
        ShowStatus(formatter.GetString(StringKeys.VaultRestored));
        return true;
    }

    /// <summary>
    /// Asks where to save the encrypted export. Returns the chosen path, or null.
    /// </summary>
    public Task<string?> ChooseExportFileAsync()
    {
        return files.PickSaveFileAsync(formatter.GetString(StringKeys.VaultExportFileName), ExportExtension);
    }

    /// <summary>
    /// Writes the whole vault, attachments included, as one file encrypted with the master
    /// password, which is checked first.
    /// </summary>
    public async Task<bool> ExportAsync(string path)
    {
        string password = ExportPassword;
        IsWorking = true;
        bool correct = await Task.Run(() => store.CheckPassword(password));

        if (!correct)
        {
            IsWorking = false;
            DialogError = formatter.GetString(StringKeys.VaultCurrentPasswordWrong);
            return false;
        }

        try
        {
            await Task.Run(async () =>
            {
                using IPendingFile file = store.Storage.CreateOutsideFile(path);
                await VaultExchange.ExportAsync(store, file.Stream, password.AsMemory(), CancellationToken.None);
                file.Commit();
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            IsWorking = false;
            DialogError = formatter.Format(StringKeys.VaultFileCouldNotWrite, exception.Message);
            return false;
        }

        IsWorking = false;
        record(PersonalAction.Exported, Path.GetFileName(path));
        ClearDialog();
        ShowStatus(formatter.Format(StringKeys.VaultExported, Path.GetFileName(path)));
        return true;
    }

    /// <summary>
    /// Asks for the export file to import. Returns false when nothing was chosen.
    /// </summary>
    public async Task<bool> ChooseImportFileAsync()
    {
        string? path = await files.PickFileAsync();

        if (path == null)
            return false;

        importPath = path;
        ImportFileName = Path.GetFileName(path);
        return true;
    }

    /// <summary>
    /// Imports the chosen export. Everything in the file is checked before anything in
    /// the vault changes; then its items are added, or replace the vault's.
    /// </summary>
    public async Task<bool> ImportAsync()
    {
        if (importPath == null)
            return false;

        string path = importPath;
        string password = ImportPassword;
        VaultImportMode mode = ImportReplaces ? VaultImportMode.Replace : VaultImportMode.Merge;
        IsWorking = true;
        int count;

        try
        {
            count = await Task.Run(async () =>
            {
                using Stream source = store.Storage.OpenOutsideFile(path);
                return await VaultExchange.ImportAsync(store, source, password.AsMemory(), mode, CancellationToken.None);
            });
        }
        catch (VaultFormatException exception)
        {
            IsWorking = false;
            DialogError = formatter.GetString(exception.Error == VaultFormatError.WrongPassword ? StringKeys.VaultImportWrongPassword : StringKeys.VaultImportDamaged);
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            IsWorking = false;
            DialogError = formatter.Format(StringKeys.VaultFileCouldNotRead, exception.Message);
            return false;
        }

        IsWorking = false;
        record(PersonalAction.Imported, Path.GetFileName(path));
        ClearDialog();
        changed();
        ShowStatus(formatter.Format(StringKeys.VaultImported, formatter.FormatCount(count, StringKeys.VaultItemCountOne, StringKeys.VaultItemCount)));
        return true;
    }
    #endregion

    #region Private Methods
    private void Save()
    {
        if (isLoading)
            return;

        VaultSettings settings = read() with
        {
            AutoLockMinutes = VaultSettings.AutoLockChoices[Math.Clamp(AutoLockIndex, 0, VaultSettings.AutoLockChoices.Count - 1)],
            ClipboardSeconds = VaultSettings.ClipboardChoices[Math.Clamp(ClipboardIndex, 0, VaultSettings.ClipboardChoices.Count - 1)],
            LockWithWindows = LockWithWindows,
            HelloEnabled = HelloEnabled
        };
        write(settings);
    }

    private async Task SetHelloAsync(bool enabled)
    {
        Save();

        if (enabled)
        {
            vaultLock.HelloEnabled = true;

            if (!await vaultLock.PrepareHelloAsync(CancellationToken.None))
            {
                vaultLock.HelloEnabled = false;
                isLoading = true;
                HelloEnabled = false;
                isLoading = false;
                Save();
                ShowStatus(formatter.GetString(StringKeys.VaultHelloNotSetUp));
            }

            return;
        }

        await vaultLock.TurnOffHelloAsync(CancellationToken.None);
    }

    private void UpdateBackupDescription()
    {
        IReadOnlyList<VaultBackupFile> backups = store.Backups();
        BackupDescription = backups.Count == 0 ? formatter.Format(StringKeys.VaultBackupsNone, VaultStore.KeptBackups) : formatter.Format(StringKeys.VaultBackupsDescription, VaultStore.KeptBackups, WhenText(backups[0].SavedAt));
    }

    private string WhenText(DateTimeOffset at)
    {
        DateTime local = at.ToLocalTime().DateTime;
        DateTime today = timeProvider.GetLocalNow().Date;
        string time = local.ToString("t", CultureInfo.CurrentCulture);

        if (local.Date == today)
            return formatter.Format(StringKeys.VaultTodayAt, time);

        if (local.Date == today.AddDays(-1))
            return formatter.Format(StringKeys.VaultYesterdayAt, time);

        return formatter.Format(StringKeys.VaultDateAt, formatter.FormatLongDate(at), time);
    }

    private void ShowStatus(string text)
    {
        StatusText = text;
        HasStatus = true;
    }
    #endregion

    #region Partial Methods
    partial void OnAutoLockIndexChanged(int value)
    {
        Save();
    }

    partial void OnClipboardIndexChanged(int value)
    {
        Save();
    }

    partial void OnLockWithWindowsChanged(bool value)
    {
        Save();
    }

    partial void OnHelloEnabledChanged(bool value)
    {
        if (!isLoading)
            _ = SetHelloAsync(value);
    }

    partial void OnNewPasswordChanged(string value)
    {
        (NewStrengthLevel, NewStrengthText) = VaultViewModel.Strength(value, formatter);
    }

    partial void OnDialogErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasDialogError));
    }
    #endregion
}
