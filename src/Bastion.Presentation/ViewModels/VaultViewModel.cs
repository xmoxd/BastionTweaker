using System.Collections.ObjectModel;
using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Vault page. First run sets a master password and shows the recovery key once.
/// After that the vault opens locked; unlocking decrypts only the index, and an item is
/// decrypted when it is opened. The vault locks after the idle time, when Windows locks,
/// sleeps or switches user, and on "Lock now"; locking wipes the keys and every decrypted
/// item. While the page is on screen the window is kept out of screen capture, and while
/// the vault is open the process is kept out of crash dumps.
///
/// Flow: <see cref="LoadAsync"/> → Create or Locked → Items, with the item view, the add
/// and edit form, Quick add, Exposed secrets and Settings. The app calls
/// <see cref="Tick"/> every second for the idle lock and the wrong-password wait, and
/// <see cref="LockFor"/> when Windows locks, sleeps or switches user.
/// </summary>
public sealed partial class VaultViewModel : ObservableObject, IDisposable
{
    #region Static Fields
    private static readonly TimeSpan copiedShownFor = TimeSpan.FromSeconds(4);
    private static readonly VaultItemType[] filterTypes = [VaultItemType.Password, VaultItemType.AccessToken, VaultItemType.Certificate, VaultItemType.SecureNote, VaultItemType.File];
    #endregion

    #region Fields
    private readonly VaultStore store;
    private bool settingsUnreadable;
    private readonly VaultLock vaultLock;
    private readonly ClipboardClearer clipboard;
    private readonly IVaultPlatform platform;
    private readonly IFolderPicker files;
    private readonly IDialogService dialogs;
    private readonly IShellLauncher launcher;
    private readonly IPersonalJournal journal;
    private readonly ReminderPublisher reminders;
    private readonly TimeProvider timeProvider;
    private readonly DisplayFormatter formatter;
    private readonly List<VaultItemRowViewModel> allRows = [];
    private VaultSettings settings = new VaultSettings();
    private bool isVisible;
    private bool isRefreshing;
    private DateTimeOffset? tryAgainAt;
    private DateTimeOffset? hideCopiedAt;
    private bool isOpenedAutomatically;
    private readonly Dictionary<string, VaultFolderRowViewModel> folderRows = new Dictionary<string, VaultFolderRowViewModel>(VaultFolders.Comparer);
    private readonly HashSet<string> closedFolders = new HashSet<string>(VaultFolders.Comparer);
    private readonly HashSet<string> closedWhileFiltering = new HashSet<string>(VaultFolders.Comparer);
    private readonly List<string> folderParents = [];
    private string? renamingFolder;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial VaultScreen Screen { get; set; } = VaultScreen.Loading;

    [ObservableProperty]
    public partial VaultPanel Panel { get; set; } = VaultPanel.Nothing;

    [ObservableProperty]
    public partial bool IsWorking { get; set; }

    [ObservableProperty]
    public partial bool IsResettingPassword { get; set; }

    [ObservableProperty]
    public partial string NewPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ConfirmPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int StrengthLevel { get; set; }

    [ObservableProperty]
    public partial string StrengthText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CreateError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RecoveryKeyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool RecoveryKeySaved { get; set; }

    [ObservableProperty]
    public partial string RecoveryStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UnlockPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UnlockError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UnlockButtonText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsWaiting { get; set; }

    [ObservableProperty]
    public partial bool CanUseHello { get; set; }

    [ObservableProperty]
    public partial bool ShowHello { get; set; }

    [ObservableProperty]
    public partial string RecoveryInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RecoveryError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NoticeTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NoticeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsNoticeOpen { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int TypeIndex { get; set; }

    [ObservableProperty]
    public partial int TagIndex { get; set; }

    [ObservableProperty]
    public partial bool FavouritesOnly { get; set; }

    [ObservableProperty]
    public partial bool ExpiringOnly { get; set; }

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsVaultEmpty { get; set; }

    /// <summary>
    /// Set by the page when it is too narrow for the list and the open item side by side.
    /// Figma: Vault - Narrow window, list and item.
    /// </summary>
    [ObservableProperty]
    public partial bool IsNarrow { get; set; }

    [ObservableProperty]
    public partial bool HasNoMatches { get; set; }

    [ObservableProperty]
    public partial VaultItemRowViewModel? SelectedRow { get; set; }

    [ObservableProperty]
    public partial VaultItemDetailViewModel? Detail { get; set; }

    [ObservableProperty]
    public partial VaultEditorViewModel? Editor { get; set; }

    [ObservableProperty]
    public partial string BannerTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BannerText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasBanner { get; set; }

    [ObservableProperty]
    public partial string CopiedText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCopiedOpen { get; set; }

    [ObservableProperty]
    public partial string QuickAddText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string QuickAddHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int QuickAddTypeIndex { get; set; }

    [ObservableProperty]
    public partial string QuickAddTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool PlainExportUnderstood { get; set; }

    [ObservableProperty]
    public partial string PlainExportTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PlainExportText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FolderDialogTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FolderDialogButton { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FolderName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int FolderParentIndex { get; set; }

    [ObservableProperty]
    public partial bool IsRenamingFolder { get; set; }

    [ObservableProperty]
    public partial string FolderError { get; set; } = string.Empty;
    #endregion

    #region Properties
    /// <summary>
    /// The items that pass the filters, in the chosen order, with no folders between them.
    /// </summary>
    public ObservableCollection<VaultItemRowViewModel> Items { get; } = [];

    /// <summary>
    /// What the list shows: folders and items as a tree.
    /// </summary>
    public ObservableCollection<object> Rows { get; } = [];

    /// <summary>
    /// Where a new folder can go: the top of the list, then every folder.
    /// </summary>
    public ObservableCollection<string> FolderParentChoices { get; } = [];

    public bool HasFolderError
    {
        get
        {
            return FolderError.Length > 0;
        }
    }

    public ObservableCollection<string> TagChoices { get; } = [];

    public IReadOnlyList<string> TypeChoices { get; }

    public IReadOnlyList<string> QuickAddTypes { get; }

    public ExposedSecretsViewModel Exposed { get; }

    public VaultSettingsViewModel Settings { get; }

    /// <summary>
    /// The file where Bastion counts wrong passwords could not be read. It is left as it is
    /// and never written over; the page says what that means.
    /// </summary>
    public bool IsStateUnreadable
    {
        get
        {
            return store.StateUnreadable;
        }
    }

    /// <summary>
    /// The vault's settings file could not be read. The usual settings are used for now and
    /// the file is never written over.
    /// </summary>
    public bool AreSettingsUnreadable
    {
        get
        {
            return settingsUnreadable;
        }
    }

    public bool IsUnlocked
    {
        get
        {
            return store.IsUnlocked;
        }
    }

    public bool CanCreate
    {
        get
        {
            return !IsWorking && NewPassword.Length >= VaultLimits.MasterPasswordMinimumLength && string.Equals(NewPassword, ConfirmPassword, StringComparison.Ordinal);
        }
    }

    public bool CanUnlock
    {
        get
        {
            return !IsWorking && !IsWaiting && UnlockPassword.Length > 0;
        }
    }

    public bool HasCreateError
    {
        get
        {
            return CreateError.Length > 0;
        }
    }

    public bool HasUnlockError
    {
        get
        {
            return UnlockError.Length > 0;
        }
    }

    public bool HasRecoveryError
    {
        get
        {
            return RecoveryError.Length > 0;
        }
    }

    public string HelloHint { get; }

    /// <summary>
    /// The vault's settings as last read or saved.
    /// </summary>
    public VaultSettings CurrentSettings
    {
        get
        {
            return settings;
        }
    }

    public bool IsCreateScreen
    {
        get
        {
            return Screen == VaultScreen.Create;
        }
    }

    public bool IsRecoveryKeyScreen
    {
        get
        {
            return Screen == VaultScreen.RecoveryKey;
        }
    }

    public bool IsLockedScreen
    {
        get
        {
            return Screen == VaultScreen.Locked;
        }
    }

    public bool IsRecoveryUnlockScreen
    {
        get
        {
            return Screen == VaultScreen.RecoveryUnlock;
        }
    }

    public bool IsItemsScreen
    {
        get
        {
            return Screen == VaultScreen.Items;
        }
    }

    public bool IsExposedScreen
    {
        get
        {
            return Screen == VaultScreen.Exposed;
        }
    }

    public bool IsSettingsScreen
    {
        get
        {
            return Screen == VaultScreen.Settings;
        }
    }

    public bool IsDetailPanel
    {
        get
        {
            return Panel == VaultPanel.Detail;
        }
    }

    public bool IsEditorPanel
    {
        get
        {
            return Panel == VaultPanel.Editor;
        }
    }

    public bool IsQuickAddPanel
    {
        get
        {
            return Panel == VaultPanel.QuickAdd;
        }
    }

    public bool IsPanelEmpty
    {
        get
        {
            return Panel == VaultPanel.Nothing;
        }
    }

    /// <summary>
    /// The empty vault's welcome, which gives way to the list and its editor once the first
    /// item is being added.
    /// </summary>
    public bool IsEmptyStateShown
    {
        get
        {
            return IsVaultEmpty && Panel is VaultPanel.Nothing or VaultPanel.Detail;
        }
    }

    /// <summary>
    /// In a narrow window the list gives way to the open item or form, which has the width
    /// to itself.
    /// </summary>
    public bool IsListShown
    {
        get
        {
            return !IsNarrow || IsPanelClosed();
        }
    }

    public bool IsPaneShown
    {
        get
        {
            return !IsNarrow || !IsPanelClosed();
        }
    }

    public bool IsBackShown
    {
        get
        {
            return IsNarrow && Panel == VaultPanel.Detail;
        }
    }
    #endregion

    public VaultViewModel(VaultStore store, VaultLock vaultLock, ClipboardClearer clipboard, IVaultPlatform platform, IFolderPicker files, IDialogService dialogs, IShellLauncher launcher, IPersonalJournal journal, IScanFileSource scanSource, ReminderPublisher reminders, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.store = store;
        this.vaultLock = vaultLock;
        this.clipboard = clipboard;
        this.platform = platform;
        this.files = files;
        this.dialogs = dialogs;
        this.launcher = launcher;
        this.journal = journal;
        this.reminders = reminders;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
        TypeChoices = [formatter.GetString(StringKeys.VaultAllTypes), .. filterTypes.Select(type => formatter.GetString(PluralTypeKey(type)))];
        QuickAddTypes = [.. filterTypes.Select(type => formatter.GetString(TypeKey(type)))];
        HelloHint = formatter.GetString(StringKeys.VaultHelloHint);
        UnlockButtonText = formatter.GetString(StringKeys.VaultUnlock);
        TagChoices.Add(formatter.GetString(StringKeys.VaultAllTags));
        Exposed = new ExposedSecretsViewModel(new ExposedSecretScanner(scanSource), new ExposedSecretMover(store, scanSource, timeProvider), platform, formatter, IgnoredFindings, IgnoreFinding, MovedAsync);
        Settings = new VaultSettingsViewModel(store, vaultLock, files, platform, formatter, timeProvider, () => settings, SaveSettings, Record, AfterBulkChange);
        platform.LockNeeded += OnLockNeeded;
    }

    #region Public Methods
    /// <summary>
    /// Shows Create the first time, Locked when a vault exists, or the open vault.
    /// </summary>
    public async Task LoadAsync()
    {
        settings = ReadSettings();
        vaultLock.HelloEnabled = settings.HelloEnabled;

        if (store.IsUnlocked)
        {
            if (Screen is VaultScreen.Loading or VaultScreen.Locked)
                Screen = VaultScreen.Items;

            Refresh();
            SelectFirstWhenNothingIsOpen();
            NotifyFileProblems();
            return;
        }

        bool exists = await Task.Run(store.Exists);
        Screen = exists ? VaultScreen.Locked : VaultScreen.Create;
        UpdateHello();
        UpdateWait();
        NotifyFileProblems();
    }

    /// <summary>
    /// Called when the page is shown or hidden; the window is kept out of screen capture
    /// while it is shown.
    /// </summary>
    public void SetVisible(bool visible)
    {
        isVisible = visible;
        platform.SetCaptureExcluded(visible);

        if (!visible)
            Detail?.EndAllReveals();
    }

    /// <summary>
    /// Called by the app every second: counts down the wrong-password wait, hides the
    /// "Copied" note, and locks after the idle time.
    /// </summary>
    public void Tick()
    {
        UpdateWait();

        if (hideCopiedAt != null && timeProvider.GetUtcNow() >= hideCopiedAt)
        {
            IsCopiedOpen = false;
            hideCopiedAt = null;
        }

        if (store.IsUnlocked && platform.IdleTime() >= TimeSpan.FromMinutes(settings.AutoLockMinutes))
            LockFor(VaultLockReason.Idle);
    }

    /// <summary>
    /// Locks for a reason from Windows or the idle timer. Windows locking, sleeping or
    /// switching user is ignored when that setting is off.
    /// </summary>
    public void LockFor(VaultLockReason reason)
    {
        if (!settings.LockWithWindows && reason is VaultLockReason.WindowsLocked or VaultLockReason.Sleep or VaultLockReason.UserSwitched)
            return;

        Lock(reason);
    }

    public void Dispose()
    {
        platform.LockNeeded -= OnLockNeeded;
        Lock(VaultLockReason.Exit);
        Exposed.Dispose();
        codeSaves.Dispose();
    }

    /// <summary>
    /// The items that expire within 7 days or have expired, for Home. Titles are given
    /// only while the vault is open; otherwise only the count is known.
    /// </summary>
    public (IReadOnlyList<(string Title, DateTimeOffset ExpiresAt)> Items, int Count) ExpiringSoon()
    {
        DateTimeOffset now = timeProvider.GetUtcNow();

        if (store.IsUnlocked && store.Session != null)
        {
            List<(string, DateTimeOffset)> soon = [.. store.Session.Entries.Where(entry => ExpiryRules.IsSoon(entry.ExpiresAt, now)).OrderBy(entry => entry.ExpiresAt).Select(entry => (entry.Title, entry.ExpiresAt!.Value))];
            return (soon, soon.Count);
        }

        VaultSettings stored = ReadSettings();
        return ([], stored.ExpiryDates.Count(date => ExpiryRules.IsSoon(date, now)));
    }

    /// <summary>
    /// Fills the plain export warning for the selected item.
    /// </summary>
    public void PreparePlainExport()
    {
        PlainExportUnderstood = false;
        PlainExportTitle = formatter.Format(StringKeys.VaultPlainExportTitle, Detail?.Title ?? string.Empty);
        PlainExportText = formatter.GetString(Detail?.Item.Type switch
        {
            VaultItemType.Password => StringKeys.VaultPlainExportPassword,
            VaultItemType.AccessToken => StringKeys.VaultPlainExportToken,
            _ => StringKeys.VaultPlainExportOther
        });
    }

    /// <summary>
    /// Writes the selected item as plain text after the warning was accepted. Attached
    /// files are not included.
    /// </summary>
    public async Task ExportPlainAsync()
    {
        if (Detail == null || !PlainExportUnderstood)
            return;

        VaultItem item = Detail.Item;
        string title = Detail.Title;
        string? path = await files.PickSaveFileAsync(title, ".txt");

        if (path == null)
            return;

        string text = VaultPlainText.Format(item, Label);

        try
        {
            await Task.Run(() =>
            {
                using IPendingFile file = store.Storage.CreateOutsideFile(path);
                file.Stream.Write(Encoding.UTF8.GetBytes(text));
                file.Commit();
            });
            Record(PersonalAction.Exported, title);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowNoticeText(formatter.GetString(StringKeys.VaultCouldNotSaveTitle), formatter.Format(StringKeys.VaultFileCouldNotWrite, exception.Message));
        }
    }

    /// <summary>
    /// Opens a closed folder in the list, or closes an open one. While the list is filtered
    /// this lasts until the filters change.
    /// </summary>
    public void ToggleFolder(VaultFolderRowViewModel row)
    {
        HashSet<string> closed = IsFiltering() ? closedWhileFiltering : closedFolders;

        if (!closed.Remove(row.Path))
            closed.Add(row.Path);

        ApplyFilter();
    }

    /// <summary>
    /// Fills the New folder dialog. The folder goes inside <paramref name="parent"/>, or at
    /// the top of the list when it is empty. Figma: Vault - New folder.
    /// </summary>
    public void PrepareNewFolder(string parent)
    {
        renamingFolder = null;
        moveIntoNewFolder.Clear();
        IsRenamingFolder = false;
        FolderDialogTitle = formatter.GetString(StringKeys.VaultNewFolderTitle);
        FolderDialogButton = formatter.GetString(StringKeys.VaultFolderCreate);
        FolderName = string.Empty;
        FolderError = string.Empty;
        FillFolderParents();
        FolderParentIndex = Math.Max(0, folderParents.FindIndex(path => VaultFolders.Comparer.Equals(path, parent)));
    }

    /// <summary>
    /// Fills the same dialog to rename a folder, which stays where it is.
    /// </summary>
    public void PrepareRenameFolder(string path)
    {
        renamingFolder = path;
        moveIntoNewFolder.Clear();
        IsRenamingFolder = true;
        FolderDialogTitle = formatter.GetString(StringKeys.VaultRenameFolderTitle);
        FolderDialogButton = formatter.GetString(StringKeys.VaultFolderRename);
        FolderName = VaultFolders.Name(path);
        FolderError = string.Empty;
        FillFolderParents();
        FolderParentIndex = Math.Max(0, folderParents.FindIndex(parent => VaultFolders.Comparer.Equals(parent, VaultFolders.Parent(path))));
    }

    /// <summary>
    /// Creates or renames the folder from the dialog. Returns false, with
    /// <see cref="FolderError"/> set, when the dialog should stay open.
    /// </summary>
    public async Task<bool> SaveFolderAsync()
    {
        if (store.Session == null)
            return false;

        string? name = VaultFolders.CleanName(FolderName);

        if (name == null)
        {
            FolderError = formatter.Format(StringKeys.VaultFolderNameInvalid, VaultFolders.MaximumNameLength);
            return false;
        }

        string? renaming = renamingFolder;
        string parent = renaming != null ? VaultFolders.Parent(renaming) : folderParents[Math.Clamp(FolderParentIndex, 0, folderParents.Count - 1)];
        string target = VaultFolders.Join(parent, name);
        bool sameFolder = renaming != null && VaultFolders.Comparer.Equals(renaming, target);

        if (!sameFolder && store.Session.Folders.Any(folder => VaultFolders.Comparer.Equals(folder, target)))
        {
            FolderError = formatter.Format(StringKeys.VaultFolderNameTaken, name);
            return false;
        }

        if (VaultFolders.Depth(target) > VaultFolders.MaximumDepth)
        {
            FolderError = formatter.Format(StringKeys.VaultFolderTooDeep, VaultFolders.MaximumDepth);
            return false;
        }

        try
        {
            if (renaming == null)
            {
                List<Guid> moving = TakeItemsForNewFolder();
                string created = await Task.Run(() =>
                {
                    string path = store.CreateFolder(parent, name);

                    if (moving.Count > 0)
                        store.MoveItems(moving, path);

                    return path;
                });
                OpenFoldersHolding(created);
                Record(PersonalAction.Created, name);
            }
            else
            {
                string renamed = await Task.Run(() => store.RenameFolder(renaming, name));
                RebaseClosedFolders(renaming, renamed);
                Record(PersonalAction.Changed, name);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            FolderError = formatter.Format(StringKeys.VaultCouldNotSave, exception.Message);
            return false;
        }

        renamingFolder = null;
        FolderError = string.Empty;
        Refresh();
        return true;
    }

    /// <summary>
    /// Deletes a folder after asking. What was in it moves up one level and nothing is
    /// deleted. Figma: Vault - Delete folder confirmation.
    /// </summary>
    public async Task DeleteFolderAsync(string path)
    {
        if (store.Session == null)
            return;

        string name = VaultFolders.Name(path);
        string parent = VaultFolders.Parent(path);
        int items = allRows.Count(row => VaultFolders.IsInside(row.Folder, path));
        int folders = store.Session.Folders.Count(folder => VaultFolders.IsInside(folder, path) && !VaultFolders.Comparer.Equals(folder, path));
        string text;

        if (items == 0 && folders == 0)
        {
            text = formatter.GetString(StringKeys.VaultDeleteFolderEmpty);
        }
        else
        {
            string contents = ContentsText(items, folders);
            text = parent.Length == 0 ? formatter.Format(StringKeys.VaultDeleteFolderMovesTop, contents) : formatter.Format(StringKeys.VaultDeleteFolderMovesInto, contents, VaultFolders.Name(parent));

            if (items > 0)
                text += Environment.NewLine + Environment.NewLine + formatter.GetString(StringKeys.VaultDeleteFolderHint);
        }

        bool confirmed = await dialogs.ConfirmAsync(formatter.Format(StringKeys.VaultDeleteFolderTitle, name), text, formatter.GetString(StringKeys.VaultDeleteFolderConfirm), formatter.GetString(StringKeys.VaultCancel));

        if (!confirmed)
            return;

        try
        {
            await Task.Run(() => store.DeleteFolder(path));
            Record(PersonalAction.Deleted, name);
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException or IOException or UnauthorizedAccessException or VaultFormatException)
        {
            ShowNoticeText(formatter.GetString(StringKeys.VaultCouldNotSaveTitle), formatter.Format(StringKeys.VaultCouldNotSave, exception.Message));
        }

        Refresh();
    }
    #endregion

    #region Private Methods
    [RelayCommand]
    private async Task CreateAsync()
    {
        string? problem = NewPasswordProblem(NewPassword, ConfirmPassword, formatter);
        CreateError = problem ?? string.Empty;

        if (problem != null)
            return;

        string password = NewPassword;
        IsWorking = true;

        try
        {
            if (IsResettingPassword)
            {
                await Task.Run(() => store.SetPasswordAfterRecovery(password));
                Record(PersonalAction.PasswordChanged, string.Empty);
                IsResettingPassword = false;
                ClearPasswords();
                await AfterUnlockAsync(VaultNotice.None);
                return;
            }

            string recoveryKey = await Task.Run(() => store.Create(password));
            ClearPasswords();
            RecoveryKeyText = SplitRecoveryKey(recoveryKey);
            RecoveryKeySaved = false;
            RecoveryStatus = string.Empty;
            platform.SetCrashDumpsExcluded(true);
            Screen = VaultScreen.RecoveryKey;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CreateError = formatter.Format(StringKeys.VaultCouldNotSave, exception.Message);
        }
        catch (PlatformNotSupportedException)
        {
            CreateError = formatter.GetString(StringKeys.VaultCryptographyMissing);
        }
        finally
        {
            IsWorking = false;
        }
    }

    [RelayCommand]
    private async Task PrintRecoveryKeyAsync()
    {
        bool printed = await platform.PrintAsync(formatter.GetString(StringKeys.VaultRecoveryPrintTitle), formatter.Format(StringKeys.VaultRecoveryPrintText, RecoveryKeyText.Replace(Environment.NewLine, "-", StringComparison.Ordinal)));

        if (printed)
            RecoveryStatus = formatter.GetString(StringKeys.VaultRecoveryPrinted);
    }

    [RelayCommand]
    private async Task SaveRecoveryKeyAsync()
    {
        string? path = await files.PickSaveFileAsync(formatter.GetString(StringKeys.VaultRecoveryFileName), ".txt");

        if (path == null)
            return;

        string text = formatter.Format(StringKeys.VaultRecoveryPrintText, RecoveryKeyText.Replace(Environment.NewLine, "-", StringComparison.Ordinal));

        try
        {
            await Task.Run(() =>
            {
                using IPendingFile file = store.Storage.CreateOutsideFile(path);
                file.Stream.Write(Encoding.UTF8.GetBytes(text));
                file.Commit();
            });
            RecoveryStatus = formatter.Format(StringKeys.VaultRecoverySaved, Path.GetFileName(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            RecoveryStatus = formatter.Format(StringKeys.VaultFileCouldNotWrite, exception.Message);
        }
    }

    [RelayCommand]
    private async Task OpenNewVaultAsync()
    {
        if (!RecoveryKeySaved)
            return;

        RecoveryKeyText = string.Empty;
        await AfterUnlockAsync(VaultNotice.None);
    }

    [RelayCommand]
    private async Task UnlockAsync()
    {
        if (!CanUnlock)
            return;

        string password = UnlockPassword;
        IsWorking = true;
        VaultUnlockResult result;

        try
        {
            result = await Task.Run(() => store.Unlock(password));
        }
        catch (PlatformNotSupportedException)
        {
            UnlockError = formatter.GetString(StringKeys.VaultCryptographyMissing);
            return;
        }
        finally
        {
            UnlockPassword = string.Empty;
            IsWorking = false;
        }

        await HandleUnlockAsync(result, true);
    }

    [RelayCommand]
    private async Task UnlockWithHelloAsync()
    {
        IsWorking = true;
        VaultUnlockResult result = await vaultLock.UnlockWithHelloAsync(CancellationToken.None);
        IsWorking = false;

        if (result.Outcome != VaultUnlockOutcome.Unlocked)
        {
            UnlockError = formatter.GetString(StringKeys.VaultHelloFailed);
            UpdateHello();
            return;
        }

        await HandleUnlockAsync(result, false);
    }

    [RelayCommand]
    private void ShowRecoveryUnlock()
    {
        RecoveryInput = string.Empty;
        RecoveryError = string.Empty;
        Screen = VaultScreen.RecoveryUnlock;
    }

    [RelayCommand]
    private void CancelRecoveryUnlock()
    {
        RecoveryInput = string.Empty;
        RecoveryError = string.Empty;
        Screen = VaultScreen.Locked;
    }

    [RelayCommand]
    private async Task UnlockWithRecoveryKeyAsync()
    {
        string recoveryKey = RecoveryInput;

        if (RecoveryKey.Parse(recoveryKey) == null)
        {
            RecoveryError = formatter.GetString(StringKeys.VaultRecoveryKeyMistyped);
            return;
        }

        IsWorking = true;
        VaultUnlockResult result;

        try
        {
            result = await Task.Run(() => store.UnlockWithRecoveryKey(recoveryKey));
        }
        catch (PlatformNotSupportedException)
        {
            RecoveryError = formatter.GetString(StringKeys.VaultCryptographyMissing);
            return;
        }
        finally
        {
            IsWorking = false;
            RecoveryInput = string.Empty;
        }

        if (result.Outcome != VaultUnlockOutcome.Unlocked)
        {
            RecoveryError = result.Outcome switch
            {
                VaultUnlockOutcome.WrongPassword => formatter.GetString(StringKeys.VaultRecoveryKeyWrong),
                VaultUnlockOutcome.TooSoon => WaitText(StringKeys.VaultTryAgainInOne, StringKeys.VaultTryAgainIn, result.Wait),
                _ => RefusedText(result.Error)
            };
            StartWait(result.Wait);
            return;
        }

        RecoveryError = string.Empty;
        ShowNotice(result.Notice);
        platform.SetCrashDumpsExcluded(true);
        IsResettingPassword = true;
        ClearPasswords();
        Screen = VaultScreen.Create;
    }

    private async Task HandleUnlockAsync(VaultUnlockResult result, bool byPassword)
    {
        switch (result.Outcome)
        {
            case VaultUnlockOutcome.Unlocked:
                UnlockError = string.Empty;
                await AfterUnlockAsync(result.Notice);

                if (byPassword && settings.HelloEnabled)
                    await vaultLock.PrepareHelloAsync(CancellationToken.None);

                break;
            case VaultUnlockOutcome.WrongPassword:
                StartWait(result.Wait);
                UnlockError = WaitText(StringKeys.VaultWrongPasswordOne, StringKeys.VaultWrongPassword, result.Wait);
                ShowNotice(result.Notice);
                break;
            case VaultUnlockOutcome.TooSoon:
                StartWait(result.Wait);
                UnlockError = WaitText(StringKeys.VaultTryAgainInOne, StringKeys.VaultTryAgainIn, result.Wait);
                break;
            case VaultUnlockOutcome.NoVault:
                Screen = VaultScreen.Create;
                break;
            default:
                UnlockError = RefusedText(result.Error);
                break;
        }
    }

    private async Task AfterUnlockAsync(VaultNotice notice)
    {
        platform.SetCrashDumpsExcluded(true);
        ShowNotice(notice);
        Screen = VaultScreen.Items;
        Panel = VaultPanel.Nothing;
        Refresh();
        SelectFirstWhenNothingIsOpen();
        await Task.Run(UpdateExpiries);
        OnPropertyChanged(nameof(IsUnlocked));
    }

    [RelayCommand]
    private void LockNow()
    {
        Lock(VaultLockReason.LockNow);
    }

    private void Lock(VaultLockReason reason)
    {
        bool wasOpen = store.IsUnlocked || Screen is VaultScreen.RecoveryKey;

        if (clipboard.IsHoldingSecret)
            clipboard.ClearNow();

        Exposed.Clear();
        CloseEditor(true);
        CloseDetail();
        SelectedRow = null;
        Items.Clear();
        Rows.Clear();
        allRows.Clear();
        folderRows.Clear();
        closedFolders.Clear();
        closedWhileFiltering.Clear();
        folderParents.Clear();
        FolderParentChoices.Clear();
        FolderName = string.Empty;
        renamingFolder = null;
        moveIntoNewFolder.Clear();
        RecoveryKeyText = string.Empty;
        QuickAddText = string.Empty;
        IsResettingPassword = false;
        ClearPasswords();
        Settings.ClearDialog();
        vaultLock.Lock(reason);
        platform.SetCrashDumpsExcluded(false);

        if (wasOpen || Screen is not (VaultScreen.Loading or VaultScreen.Create))
            Screen = VaultScreen.Locked;

        UpdateHello();
        OnPropertyChanged(nameof(IsUnlocked));
    }

    private void Refresh()
    {
        if (store.Session == null)
            return;

        isRefreshing = true;
        DateTimeOffset now = timeProvider.GetUtcNow();
        allRows.Clear();

        foreach (VaultIndexEntry entry in store.Session.Entries)
        {
            ExpiryBadge badge = ExpiryRules.Badge(entry.ExpiresAt, now);
            allRows.Add(new VaultItemRowViewModel(entry, TypeText(entry), badge, BadgeText(badge, entry.ExpiresAt, now)));
        }

        string? selectedTag = TagIndex > 0 && TagIndex < TagChoices.Count ? TagChoices[TagIndex] : null;
        TagChoices.Clear();
        TagChoices.Add(formatter.GetString(StringKeys.VaultAllTags));

        foreach (string tag in VaultSearch.Tags(store.Session.Entries))
            TagChoices.Add(tag);

        HashSet<string> known = new HashSet<string>(store.Session.Folders, VaultFolders.Comparer);

        foreach (string gone in folderRows.Keys.Where(path => !known.Contains(path)).ToList())
            folderRows.Remove(gone);

        closedFolders.RemoveWhere(path => !known.Contains(path));

        TagIndex = selectedTag == null ? 0 : Math.Max(0, TagChoices.IndexOf(selectedTag));
        isRefreshing = false;
        UpdateBanner(now);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (isRefreshing || store.Session == null)
            return;

        VaultItemType? type = TypeIndex > 0 && TypeIndex <= filterTypes.Length ? filterTypes[TypeIndex - 1] : null;
        string? tag = TagIndex > 0 && TagIndex < TagChoices.Count ? TagChoices[TagIndex] : null;
        DateTimeOffset now = timeProvider.GetUtcNow();
        HashSet<Guid> found = [.. VaultSearch.Find(store.Session.Entries, SearchText, type, tag, FavouritesOnly).Select(entry => entry.Id)];
        Guid? selected = SelectedRow?.Id;
        Items.Clear();

        foreach (VaultItemRowViewModel row in SortedItems(allRows.Where(row => found.Contains(row.Id) && (!ExpiringOnly || ExpiryRules.IsSoon(row.Entry.ExpiresAt, now)))))
            Items.Add(row);

        bool filtering = IsFiltering();
        IReadOnlyList<string> folders = store.Session.Folders;
        VaultFolderList.Sync(Rows, VaultFolderList.Build(folders, Items, filtering, FolderRow, path => !(filtering ? closedWhileFiltering : closedFolders).Contains(path)));
        int folderCount = filtering ? FoldersHolding(Items).Count : folders.Count;
        IsVaultEmpty = allRows.Count == 0 && folders.Count == 0;
        HasNoMatches = !IsVaultEmpty && Rows.Count == 0;
        string itemsText = formatter.FormatCount(Items.Count, StringKeys.VaultItemCountOne, StringKeys.VaultItemCount);
        CountText = folderCount == 0 ? itemsText : formatter.Format(StringKeys.VaultCountWithFolders, itemsText, formatter.FormatCount(folderCount, StringKeys.VaultFolderCountOne, StringKeys.VaultFolderCount));
        VaultItemRowViewModel? again = selected == null ? null : Items.FirstOrDefault(row => row.Id == selected);

        if (!ReferenceEquals(again, SelectedRow))
        {
            isRefreshing = true;
            SelectedRow = again;
            isRefreshing = false;
        }
    }

    /// <summary>
    /// The open vault starts with its first item shown, as in Figma, so the right side is never
    /// left empty when there is something to show.
    /// </summary>
    private void SelectFirstWhenNothingIsOpen()
    {
        if (IsNarrow || Panel != VaultPanel.Nothing || SelectedRow != null)
            return;

        VaultItemRowViewModel? first = Rows.OfType<VaultItemRowViewModel>().FirstOrDefault();

        if (first == null)
            return;

        SelectedRow = first;
        isOpenedAutomatically = true;
    }

    private bool IsFiltering()
    {
        return SearchText.Trim().Length > 0 || TypeIndex > 0 || TagIndex > 0 || FavouritesOnly || ExpiringOnly;
    }

    /// <summary>
    /// A folder opened or closed while filtering goes back to how it was when the filters
    /// change.
    /// </summary>
    private void ChangeFilter()
    {
        closedWhileFiltering.Clear();
        ApplyFilter();
    }

    private VaultFolderRowViewModel FolderRow(string path)
    {
        if (!folderRows.TryGetValue(path, out VaultFolderRowViewModel? row))
        {
            row = new VaultFolderRowViewModel(path);
            folderRows[path] = row;
        }

        return row;
    }

    /// <summary>
    /// Opens every folder that holds <paramref name="path"/>, and the folder itself, so what
    /// was just saved there is in sight.
    /// </summary>
    private bool OpenFoldersHolding(string path)
    {
        bool changed = false;
        string current = path;

        while (current.Length > 0)
        {
            changed |= closedFolders.Remove(current);
            changed |= closedWhileFiltering.Remove(current);
            current = VaultFolders.Parent(current);
        }

        return changed;
    }

    /// <summary>
    /// A renamed folder, and every folder inside it, stays closed if it was closed.
    /// </summary>
    private void RebaseClosedFolders(string from, string to)
    {
        List<string> moved = [.. closedFolders.Where(path => VaultFolders.IsInside(path, from))];

        foreach (string path in moved)
        {
            closedFolders.Remove(path);
            closedFolders.Add(VaultFolders.Rebase(path, from, to));
        }
    }

    private void FillFolderParents()
    {
        folderParents.Clear();
        FolderParentChoices.Clear();
        folderParents.Add(string.Empty);
        FolderParentChoices.Add(formatter.GetString(StringKeys.VaultFolderTop));

        foreach (string folder in store.Session?.Folders ?? [])
        {
            folderParents.Add(folder);
            FolderParentChoices.Add(VaultFolderList.Label(folder));
        }
    }

    private string ContentsText(int items, int folders)
    {
        string itemsText = formatter.FormatCount(items, StringKeys.VaultItemCountOne, StringKeys.VaultItemCount);
        string foldersText = formatter.FormatCount(folders, StringKeys.VaultFolderCountOne, StringKeys.VaultFolderCount);

        if (folders == 0)
            return itemsText;

        return items == 0 ? foldersText : formatter.Format(StringKeys.VaultItemsAndFolders, itemsText, foldersText);
    }

    /// <summary>
    /// Quick add is a dialog over the page, so it leaves the list in place.
    /// </summary>
    private void NotifyNarrowLayout()
    {
        OnPropertyChanged(nameof(IsListShown));
        OnPropertyChanged(nameof(IsPaneShown));
        OnPropertyChanged(nameof(IsBackShown));
    }

    private bool IsPanelClosed()
    {
        return Panel is VaultPanel.Nothing or VaultPanel.QuickAdd;
    }

    private void UpdateBanner(DateTimeOffset now)
    {
        List<VaultItemRowViewModel> soon = [.. allRows.Where(row => ExpiryRules.IsSoon(row.Entry.ExpiresAt, now)).OrderBy(row => row.Entry.ExpiresAt)];
        HasBanner = soon.Count > 0;

        if (!HasBanner)
        {
            ExpiringOnly = false;
            return;
        }

        BannerTitle = formatter.FormatCount(soon.Count, StringKeys.VaultBannerTitleOne, StringKeys.VaultBannerTitle);
        BannerText = string.Join(" ", soon.Take(3).Select(row => ExpirySentence(row.Title, row.Entry.ExpiresAt!.Value, now)));

        if (soon.Count > 3)
            BannerText += " " + formatter.Format(StringKeys.VaultBannerMore, soon.Count - 3);
    }

    private void OpenDetail(VaultItemRowViewModel row)
    {
        CloseEditor(true);
        CloseDetail();

        try
        {
            VaultItem item = store.Open(row.Id);
            DateTimeOffset now = timeProvider.GetUtcNow();
            Detail = new VaultItemDetailViewModel(item, row.Entry, TypeText(row.Entry), row.BadgeText, formatter, now, Copy, SaveAttachmentAsync, CopyCode, MarkCodeUsedAsync);
            Panel = VaultPanel.Detail;
        }
        catch (VaultFormatException exception)
        {
            ShowNoticeText(formatter.GetString(StringKeys.VaultItemDamagedTitle), RefusedText(exception.Error));
            Panel = VaultPanel.Nothing;
        }
    }

    private void CloseDetail()
    {
        VaultItemDetailViewModel? detail = Detail;
        Detail = null;
        detail?.Dispose();

        if (Panel == VaultPanel.Detail)
            Panel = VaultPanel.Nothing;
    }

    private void CloseEditor(bool discard)
    {
        VaultEditorViewModel? editor = Editor;

        if (editor == null)
            return;

        if (discard)
            editor.Discard();

        Editor = null;
        editor.Dispose();

        if (Panel == VaultPanel.Editor)
            Panel = Detail == null ? VaultPanel.Nothing : VaultPanel.Detail;
    }

    private void Copy(VaultFieldViewModel field)
    {
        CopySecret(field.Value.Reveal(), Detail?.Title ?? string.Empty);
    }

    private void CopySecret(string value, string title)
    {
        clipboard.Copy(value, TimeSpan.FromSeconds(settings.ClipboardSeconds));
        Record(PersonalAction.Copied, title);
        CopiedText = formatter.Format(StringKeys.VaultCopied, settings.ClipboardSeconds);
        IsCopiedOpen = true;
        hideCopiedAt = timeProvider.GetUtcNow() + copiedShownFor;
    }

    private async Task SaveAttachmentAsync(VaultAttachment attachment)
    {
        string title = Detail?.Title ?? attachment.FileName;
        string? path = await files.PickSaveFileAsync(Path.GetFileNameWithoutExtension(attachment.FileName), Path.GetExtension(attachment.FileName));

        if (path == null)
            return;

        try
        {
            await Task.Run(async () =>
            {
                using IPendingFile file = store.Storage.CreateOutsideFile(path);
                await store.ReadAttachmentAsync(attachment.Id, file.Stream, CancellationToken.None);
                file.Commit();
            });
            Record(PersonalAction.Exported, title);
        }
        catch (VaultFormatException exception)
        {
            ShowNoticeText(formatter.GetString(StringKeys.VaultItemDamagedTitle), RefusedText(exception.Error));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowNoticeText(formatter.GetString(StringKeys.VaultCouldNotSaveTitle), formatter.Format(StringKeys.VaultFileCouldNotWrite, exception.Message));
        }
    }

    /// <summary>
    /// "Back to list" in a narrow window closes the open item.
    /// </summary>
    [RelayCommand]
    private void BackToList()
    {
        SelectedRow = null;
    }

    [RelayCommand]
    private void AddItem(VaultItemType type)
    {
        CloseEditor(true);
        Editor = new VaultEditorViewModel(type, null, store, files, formatter, timeProvider);
        Panel = VaultPanel.Editor;
    }

    [RelayCommand]
    private void EditSelected()
    {
        if (Detail == null)
            return;

        CloseEditor(true);
        Editor = new VaultEditorViewModel(Detail.Item.Type, Detail.Item, store, files, formatter, timeProvider);
        Panel = VaultPanel.Editor;
    }

    [RelayCommand]
    private async Task SaveEditorAsync()
    {
        VaultEditorViewModel? editor = Editor;

        if (editor == null || !editor.Validate())
            return;

        IsWorking = true;

        try
        {
            await editor.PrepareCertificateAsync(CancellationToken.None);
            VaultIndexEntry entry = await Task.Run(() =>
            {
                using VaultItem item = editor.ItemId == null ? new VaultItem { Id = Guid.NewGuid(), Type = editor.Type, CreatedAt = timeProvider.GetUtcNow() } : store.Open(editor.ItemId.Value);
                editor.Apply(item);
                return store.Save(item);
            });
            Record(editor.IsNew ? PersonalAction.Created : PersonalAction.Changed, entry.Title);
            string? codesFile = editor.CodesFileToDelete;
            CloseEditor(false);
            await DeleteCodesFileAsync(codesFile);
            Refresh();
            await Task.Run(UpdateExpiries);
            SelectEntry(entry.Id);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or VaultFormatException)
        {
            editor.ErrorText = formatter.Format(StringKeys.VaultCouldNotSave, exception.Message);
        }
        finally
        {
            IsWorking = false;
        }
    }

    [RelayCommand]
    private void CancelEditor()
    {
        CloseEditor(true);
    }

    [RelayCommand]
    private async Task ToggleFavouriteAsync()
    {
        if (Detail == null)
            return;

        Guid id = Detail.Item.Id;
        VaultIndexEntry entry = await Task.Run(() =>
        {
            using VaultItem item = store.Open(id);
            item.Favourite = !item.Favourite;
            return store.Save(item);
        });
        Record(PersonalAction.Changed, entry.Title);
        Refresh();
        SelectEntry(id);
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        if (Detail == null)
            return;

        string title = Detail.Title;
        Guid id = Detail.Item.Id;
        bool confirmed = await dialogs.ConfirmAsync(formatter.Format(StringKeys.VaultDeleteTitle, title), formatter.GetString(StringKeys.VaultDeleteText), formatter.GetString(StringKeys.VaultDeleteConfirm), formatter.GetString(StringKeys.VaultCancel));

        if (!confirmed)
            return;

        CloseDetail();
        await Task.Run(() => store.Delete(id));
        Record(PersonalAction.Deleted, title);
        Refresh();
        await Task.Run(UpdateExpiries);
    }

    [RelayCommand]
    private void OpenQuickAdd()
    {
        QuickAddText = string.Empty;
        QuickAddTitle = string.Empty;
        QuickAddHint = formatter.GetString(StringKeys.VaultQuickAddHintEmpty);
        QuickAddTypeIndex = 0;
    }

    [RelayCommand]
    private void ContinueQuickAdd()
    {
        if (QuickAddText.Trim().Length == 0)
            return;

        VaultItemType type = filterTypes[Math.Clamp(QuickAddTypeIndex, 0, filterTypes.Length - 1)];
        string text = QuickAddText;
        string? tokenKind = SecretPatterns.FindTokenKind(text.Trim());
        AddItem(type);
        Editor!.FillFromQuickAdd(text, QuickAddTitle.Trim());

        if (type == VaultItemType.AccessToken && tokenKind != null)
            Editor.SuggestService(ServiceOf(tokenKind));

        QuickAddText = string.Empty;
    }

    [RelayCommand]
    private void CancelQuickAdd()
    {
        QuickAddText = string.Empty;
        QuickAddTitle = string.Empty;
    }

    [RelayCommand]
    private void ShowExpiring()
    {
        ExpiringOnly = !ExpiringOnly;
    }

    [RelayCommand]
    private async Task OpenExposedAsync()
    {
        CloseEditor(true);
        Screen = VaultScreen.Exposed;
        await Exposed.ScanAsync();
    }

    [RelayCommand]
    private Task ScanAgainAsync()
    {
        return Exposed.ScanAsync();
    }

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        CloseEditor(true);
        Screen = VaultScreen.Settings;
        await Settings.LoadAsync();
    }

    [RelayCommand]
    private void BackToVault()
    {
        Exposed.Cancel();
        Screen = store.IsUnlocked ? VaultScreen.Items : VaultScreen.Locked;
        Refresh();
    }

    [RelayCommand]
    private void CloseNotice()
    {
        IsNoticeOpen = false;
    }

    private async Task MovedAsync(ExposedSecretFinding finding, MoveToVaultResult result)
    {
        Record(PersonalAction.Moved, Path.GetFileName(finding.Path));
        Refresh();
        await Task.Run(UpdateExpiries);
    }

    private HashSet<string> IgnoredFindings()
    {
        return new HashSet<string>(settings.IgnoredFindings, StringComparer.OrdinalIgnoreCase);
    }

    private void IgnoreFinding(string path)
    {
        SaveSettings(settings with { IgnoredFindings = [.. settings.IgnoredFindings, path] });
    }

    private void AfterBulkChange()
    {
        CloseDetail();
        Refresh();
        _ = Task.Run(UpdateExpiries);
    }

    private void SelectEntry(Guid id)
    {
        VaultItemRowViewModel? row = Items.FirstOrDefault(row => row.Id == id);

        if (row == null)
            return;

        if (OpenFoldersHolding(row.Folder))
            ApplyFilter();

        if (ReferenceEquals(row, SelectedRow))
        {
            OpenDetail(row);
            return;
        }

        SelectedRow = row;
    }

    /// <summary>
    /// Keeps the expiry dates (dates only) beside the vault for Home and the reminders,
    /// then writes the reminder list.
    /// </summary>
    private void UpdateExpiries()
    {
        if (store.Session == null)
            return;

        List<DateTimeOffset> dates = [.. store.Session.Entries.Where(entry => entry.ExpiresAt != null).Select(entry => entry.ExpiresAt!.Value).Order()];

        if (!dates.SequenceEqual(settings.ExpiryDates))
            SaveSettings(settings with { ExpiryDates = dates });

        reminders.Publish();
    }

    private void NotifyFileProblems()
    {
        OnPropertyChanged(nameof(IsStateUnreadable));
        OnPropertyChanged(nameof(AreSettingsUnreadable));
    }

    private VaultSettings ReadSettings()
    {
        try
        {
            byte[]? bytes = store.Storage.ReadSettings();

            if (bytes == null)
                return new VaultSettings();

            VaultSettings? read = VaultSettingsCodec.TryParse(bytes);
            settingsUnreadable = read == null;
            return read ?? new VaultSettings();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new VaultSettings();
        }
    }

    private void SaveSettings(VaultSettings next)
    {
        settings = next;
        vaultLock.HelloEnabled = next.HelloEnabled;

        // A settings file that could not be read is never written over: the change holds
        // for this session only.
        if (settingsUnreadable)
            return;

        try
        {
            store.Storage.WriteSettings(VaultSettingsCodec.Serialize(next));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Kept for this session; the next change tries again.
        }
    }

    private void Record(PersonalAction action, string subject)
    {
        try
        {
            journal.Write(new PersonalChange { Id = Guid.NewGuid().ToString("N"), Area = PersonalArea.Vault, Action = action, Subject = subject, At = timeProvider.GetUtcNow() });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // History is a record; failing to write it never stops the action.
        }
    }

    private void StartWait(TimeSpan wait)
    {
        tryAgainAt = wait > TimeSpan.Zero ? timeProvider.GetUtcNow() + wait : null;
        UpdateWait();
    }

    private void UpdateWait()
    {
        if (tryAgainAt == null && Screen == VaultScreen.Locked && !IsWaiting)
        {
            TimeSpan stored = store.IsUnlocked ? TimeSpan.Zero : SafeWait();

            if (stored > TimeSpan.Zero)
                tryAgainAt = timeProvider.GetUtcNow() + stored;
        }

        TimeSpan left = tryAgainAt == null ? TimeSpan.Zero : tryAgainAt.Value - timeProvider.GetUtcNow();

        if (left > TimeSpan.Zero)
        {
            IsWaiting = true;
            UnlockButtonText = formatter.Format(StringKeys.VaultUnlockWaiting, Seconds(left));

            if (UnlockError.Length > 0)
                UnlockError = WaitText(StringKeys.VaultWrongPasswordOne, StringKeys.VaultWrongPassword, left);

            return;
        }

        tryAgainAt = null;

        // The wait is over, but the last try was still wrong: say so until the next try.
        if (IsWaiting)
        {
            IsWaiting = false;

            if (UnlockError.Length > 0)
                UnlockError = formatter.GetString(StringKeys.VaultWrongPasswordReady);
        }

        UnlockButtonText = formatter.GetString(StringKeys.VaultUnlock);
    }

    private TimeSpan SafeWait()
    {
        try
        {
            return store.WaitBeforeNextTry();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return TimeSpan.Zero;
        }
    }

    private void UpdateHello()
    {
        ShowHello = settings.HelloEnabled;
        CanUseHello = vaultLock.CanUnlockWithHello;
    }

    private void ShowNotice(VaultNotice notice)
    {
        switch (notice)
        {
            case VaultNotice.StateMissing:
                ShowNoticeText(formatter.GetString(StringKeys.VaultStateMissingTitle), formatter.GetString(StringKeys.VaultStateMissingText));
                break;
            case VaultNotice.OlderThanLastSeen:
                ShowNoticeText(formatter.GetString(StringKeys.VaultOlderTitle), formatter.GetString(StringKeys.VaultOlderText));
                break;
            default:
                break;
        }
    }

    private void ShowNoticeText(string title, string text)
    {
        NoticeTitle = title;
        NoticeText = text;
        IsNoticeOpen = true;
    }

    private void ClearPasswords()
    {
        NewPassword = string.Empty;
        ConfirmPassword = string.Empty;
        UnlockPassword = string.Empty;
        CreateError = string.Empty;
    }

    private string RefusedText(VaultFormatError? error)
    {
        return formatter.GetString(error switch
        {
            VaultFormatError.UnknownVersion => StringKeys.VaultRefusedVersion,
            VaultFormatError.SettingsOutOfRange => StringKeys.VaultRefusedSettings,
            VaultFormatError.Truncated => StringKeys.VaultRefusedTruncated,
            VaultFormatError.RolledBack => StringKeys.VaultRefusedRolledBack,
            VaultFormatError.NotAVault => StringKeys.VaultRefusedNotAVault,
            _ => StringKeys.VaultRefusedDamaged
        });
    }

    private string TypeText(VaultIndexEntry entry)
    {
        if (entry.Type == VaultItemType.Certificate && entry.Subtitle.Length > 0 && !SecretPatterns.IsCertificateFileName(entry.Subtitle))
            return formatter.GetString(StringKeys.VaultTypeKeyFile);

        return formatter.GetString(TypeKey(entry.Type));
    }

    private string BadgeText(ExpiryBadge badge, DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        if (badge == ExpiryBadge.None || expiresAt == null)
            return string.Empty;

        if (badge == ExpiryBadge.Expired)
            return formatter.GetString(StringKeys.VaultBadgeExpired);

        int days = ExpiryRules.DaysLeft(expiresAt.Value, now);

        if (days <= 0)
            return formatter.GetString(StringKeys.VaultBadgeToday);

        return days == 1 ? formatter.GetString(StringKeys.VaultBadgeTomorrow) : formatter.Format(StringKeys.VaultBadgeInDays, days);
    }

    private string ExpirySentence(string title, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        if (expiresAt <= now)
            return formatter.Format(StringKeys.VaultSentenceExpired, title);

        int days = ExpiryRules.DaysLeft(expiresAt, now);

        if (days <= 0)
            return formatter.Format(StringKeys.VaultSentenceToday, title);

        return days == 1 ? formatter.Format(StringKeys.VaultSentenceTomorrow, title) : formatter.Format(StringKeys.VaultSentenceInDays, title, days);
    }

    private string Label(string fieldName)
    {
        string? key = fieldName switch
        {
            VaultFieldNames.Username => StringKeys.VaultFieldUsername,
            VaultFieldNames.Password => StringKeys.VaultFieldPassword,
            VaultFieldNames.Website => StringKeys.VaultFieldWebsite,
            VaultFieldNames.Service => StringKeys.VaultFieldService,
            VaultFieldNames.Token => StringKeys.VaultFieldToken,
            VaultFieldNames.Scopes => StringKeys.VaultFieldScopes,
            VaultFieldNames.Created => StringKeys.VaultFieldCreated,
            VaultFieldNames.Expires => StringKeys.VaultFieldExpires,
            VaultFieldNames.Subject => StringKeys.VaultFieldSubject,
            VaultFieldNames.Issuer => StringKeys.VaultFieldIssuer,
            VaultFieldNames.Thumbprint => StringKeys.VaultFieldThumbprint,
            VaultFieldNames.ValidFrom => StringKeys.VaultFieldValidFrom,
            VaultFieldNames.Passphrase => StringKeys.VaultFieldPassphrase,
            VaultFieldNames.Note => StringKeys.VaultFieldNote,
            VaultFieldNames.BackupCodePrefix => StringKeys.VaultFieldBackupCode,
            VaultPlainText.UsedLabel => StringKeys.VaultBackupCodeUsedWord,
            _ => null
        };
        return key == null ? fieldName : formatter.GetString(key);
    }

    /// <summary>
    /// The wait after a wrong password, in the singular when it is one second.
    /// </summary>
    private string WaitText(string oneKey, string otherKey, TimeSpan wait)
    {
        int seconds = Seconds(wait);
        return seconds == 1 ? formatter.GetString(oneKey) : formatter.Format(otherKey, seconds);
    }
    #endregion

    #region Partial Methods
    partial void OnPanelChanged(VaultPanel value)
    {
        OnPropertyChanged(nameof(IsDetailPanel));
        OnPropertyChanged(nameof(IsEditorPanel));
        OnPropertyChanged(nameof(IsQuickAddPanel));
        OnPropertyChanged(nameof(IsPanelEmpty));
        OnPropertyChanged(nameof(IsEmptyStateShown));
        NotifyNarrowLayout();
    }

    /// <summary>
    /// An item the vault opened by itself gives way to the list when the window narrows; one
    /// the person opened stays open.
    /// </summary>
    partial void OnIsNarrowChanged(bool value)
    {
        if (value && isOpenedAutomatically && Panel == VaultPanel.Detail)
            SelectedRow = null;

        NotifyNarrowLayout();
    }

    partial void OnIsVaultEmptyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmptyStateShown));
    }

    partial void OnScreenChanged(VaultScreen value)
    {
        NotifyFileProblems();
        OnPropertyChanged(nameof(IsCreateScreen));
        OnPropertyChanged(nameof(IsRecoveryKeyScreen));
        OnPropertyChanged(nameof(IsLockedScreen));
        OnPropertyChanged(nameof(IsRecoveryUnlockScreen));
        OnPropertyChanged(nameof(IsItemsScreen));
        OnPropertyChanged(nameof(IsExposedScreen));
        OnPropertyChanged(nameof(IsSettingsScreen));

        if (value != VaultScreen.Locked)
            UnlockError = string.Empty;

        UpdateWait();
    }

    partial void OnNewPasswordChanged(string value)
    {
        (StrengthLevel, StrengthText) = Strength(value, formatter);
        OnPropertyChanged(nameof(CanCreate));
    }

    partial void OnConfirmPasswordChanged(string value)
    {
        OnPropertyChanged(nameof(CanCreate));
    }

    partial void OnIsWorkingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCreate));
        OnPropertyChanged(nameof(CanUnlock));
    }

    partial void OnIsWaitingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanUnlock));
    }

    partial void OnUnlockPasswordChanged(string value)
    {
        OnPropertyChanged(nameof(CanUnlock));
    }

    partial void OnCreateErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasCreateError));
    }

    partial void OnUnlockErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasUnlockError));
    }

    partial void OnRecoveryErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasRecoveryError));
    }

    partial void OnFolderErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasFolderError));
    }

    partial void OnSearchTextChanged(string value)
    {
        ChangeFilter();
    }

    partial void OnTypeIndexChanged(int value)
    {
        ChangeFilter();
    }

    partial void OnTagIndexChanged(int value)
    {
        ChangeFilter();
    }

    partial void OnFavouritesOnlyChanged(bool value)
    {
        ChangeFilter();
    }

    partial void OnExpiringOnlyChanged(bool value)
    {
        ChangeFilter();
    }

    partial void OnSelectedRowChanged(VaultItemRowViewModel? value)
    {
        if (isRefreshing)
            return;

        isOpenedAutomatically = false;

        if (value == null)
        {
            if (Panel == VaultPanel.Detail)
                CloseDetail();

            return;
        }

        OpenDetail(value);
    }

    partial void OnQuickAddTextChanged(string value)
    {
        string text = value.Trim();

        if (text.Length == 0)
        {
            QuickAddHint = formatter.GetString(StringKeys.VaultQuickAddHintEmpty);
            return;
        }

        VaultItemType type = SecretPatterns.Suggest(text);
        string? tokenKind = SecretPatterns.FindTokenKind(text);
        QuickAddTypeIndex = Array.IndexOf(filterTypes, type);
        QuickAddHint = type switch
        {
            VaultItemType.AccessToken when tokenKind != null => formatter.Format(StringKeys.VaultQuickAddHintToken, tokenKind, text.Length),
            VaultItemType.Certificate => formatter.GetString(StringKeys.VaultQuickAddHintKey),
            VaultItemType.SecureNote => formatter.GetString(StringKeys.VaultQuickAddHintNote),
            _ => formatter.GetString(StringKeys.VaultQuickAddHintPassword)
        };

        if (QuickAddTitle.Length == 0 && type == VaultItemType.AccessToken && tokenKind != null)
            QuickAddTitle = tokenKind;
    }
    #endregion

    #region Event Handlers
    private void OnLockNeeded(object? sender, VaultLockReason reason)
    {
        LockFor(reason);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Every folder that holds one of the rows, at any depth.
    /// </summary>
    private static HashSet<string> FoldersHolding(IEnumerable<VaultItemRowViewModel> rows)
    {
        HashSet<string> holding = new HashSet<string>(VaultFolders.Comparer);

        foreach (VaultItemRowViewModel row in rows)
        {
            string current = row.Folder;

            while (current.Length > 0 && holding.Add(current))
                current = VaultFolders.Parent(current);
        }

        return holding;
    }

    /// <summary>
    /// What is wrong with a new master password, or null: at least 12 characters, and the
    /// confirmation must match.
    /// </summary>
    public static string? NewPasswordProblem(string password, string confirm, DisplayFormatter formatter)
    {
        if (password.Length < VaultLimits.MasterPasswordMinimumLength)
            return formatter.Format(StringKeys.VaultPasswordTooShort, VaultLimits.MasterPasswordMinimumLength);

        if (!string.Equals(password, confirm, StringComparison.Ordinal))
            return formatter.GetString(StringKeys.VaultPasswordsDiffer);

        return null;
    }

    /// <summary>
    /// The strength meter: no estimate under 12 characters, then Weak, Fair, Good or Strong.
    /// </summary>
    public static (int Level, string Text) Strength(string password, DisplayFormatter formatter)
    {
        if (password.Length == 0)
            return (0, string.Empty);

        if (password.Length < VaultLimits.MasterPasswordMinimumLength)
            return (0, formatter.Format(StringKeys.VaultPasswordTooShort, VaultLimits.MasterPasswordMinimumLength));

        PasswordStrength strength = PasswordStrengthMeter.Measure(password);
        return ((int)strength, formatter.GetString(StrengthKey(strength)));
    }

    public static string StrengthKey(PasswordStrength strength)
    {
        return strength switch
        {
            PasswordStrength.Strong => StringKeys.VaultStrengthStrong,
            PasswordStrength.Good => StringKeys.VaultStrengthGood,
            PasswordStrength.Fair => StringKeys.VaultStrengthFair,
            PasswordStrength.Weak => StringKeys.VaultStrengthWeak,
            _ => StringKeys.VaultStrengthTooShort
        };
    }

    public static string TypeKey(VaultItemType type)
    {
        return type switch
        {
            VaultItemType.Password => StringKeys.VaultTypePassword,
            VaultItemType.AccessToken => StringKeys.VaultTypeToken,
            VaultItemType.Certificate => StringKeys.VaultTypeCertificate,
            VaultItemType.SecureNote => StringKeys.VaultTypeNote,
            _ => StringKeys.VaultTypeFile
        };
    }

    private static string PluralTypeKey(VaultItemType type)
    {
        return type switch
        {
            VaultItemType.Password => StringKeys.VaultTypesPassword,
            VaultItemType.AccessToken => StringKeys.VaultTypesToken,
            VaultItemType.Certificate => StringKeys.VaultTypesCertificate,
            VaultItemType.SecureNote => StringKeys.VaultTypesNote,
            _ => StringKeys.VaultTypesFile
        };
    }

    private static int Seconds(TimeSpan wait)
    {
        return Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
    }

    private static string SplitRecoveryKey(string recoveryKey)
    {
        string[] groups = recoveryKey.Split('-');

        if (groups.Length < 2)
            return recoveryKey;

        int half = groups.Length / 2;
        return string.Join('-', groups.Take(half)) + Environment.NewLine + string.Join('-', groups.Skip(half));
    }

    private static string ServiceOf(string tokenKind)
    {
        int space = tokenKind.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 ? tokenKind[..space] : tokenKind;
    }
    #endregion
}
