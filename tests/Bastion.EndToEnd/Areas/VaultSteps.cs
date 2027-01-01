using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using Bastion.Vault.Format;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Exceptions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// The vault, from its first run to its exposed-secrets scan, done in the window and then
/// checked on the machine. After every step the runner searches every file Bastion wrote,
/// History, the logs and its own results for each secret typed so far, checks that each
/// vault file belongs to the signed-in user, and that no Bastion process used the network.
///
/// Secrets are made at run time, kept in memory only and typed with TypeSecret, so neither
/// the log nor the run's saved state ever holds one. The steps run from the installed copy
/// when Bastion is installed.
/// </summary>
public static class VaultSteps
{
    #region Constants
    public const string Area = "Vault";
    public const string TokenTitle = "E2E Deploy token";
    public const string CertificateTitle = "E2E Test certificate";
    private const string MailTitle = "E2E Mail";
    private const string NoteTitle = "E2E Note";
    private const string FileTitle = "E2E File";
    private const string LargeTitle = "E2E Large file";
    private const string GeneratedTitle = "E2E Generated";
    private const string QuickTitle = "E2E Quick token";
    private const string MarkerTitle = "E2E Restore marker";
    private const string CertificateSubject = "Bastion E2E Test Certificate";
    private const string LinkTarget = @"C:\BastionE2E-link-target";
    private const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
    private const int LargeMegabytes = 300;
    private const long LargeMemoryLimit = 160L * 1024 * 1024;
    private const int ClipboardSeconds = 10;
    private const int KeptBackups = 10;
    private const int WrongAttempts = 5;
    private const int LongestReadableRun = 20;
    private static readonly TimeSpan CreateWait = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan SaveWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LargeWait = TimeSpan.FromMinutes(8);
    private static readonly TimeSpan IdleWait = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan HostUnlockWait = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan ScanWait = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan DelayWait = TimeSpan.FromSeconds(90);
    private const string RecoveryKeyPattern = "^([A-Za-z0-9]{4}-){7}[A-Za-z0-9]{4}$";
    #endregion

    #region Static Fields
    private static string? masterPassword;
    private static string? recoveryKey;
    private static string? mailPassword;
    private static string? fileContent;
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("vault-create", Area, "First run: the strength meter, a mismatch, the recovery key saved as a file, then a vault file with nothing readable", Checked(CreateVault)),
            new E2EStep("vault-items", Area, "One item of each type, with a test certificate made here and installed nowhere", Checked(AddItems)),
            new E2EStep("vault-copy", Area, "Copy keeps the value out of clipboard history and clears it after the set time, unless something else was copied", Checked(CopyAndClear)),
            new E2EStep("vault-large", Area, "A 300 MB attachment is encrypted with bounded memory and saved back with the same SHA-256", Checked(LargeAttachment)) { Limit = TimeSpan.FromMinutes(20) },
            new E2EStep("vault-search", Area, "Search, the type and tag filters and favourites", Checked(SearchAndFilter)),
            new E2EStep("vault-edit", Area, "Editing keeps the earlier value; the generator and Quick add", Checked(EditGenerateQuickAdd)),
            new E2EStep("vault-lock", Area, "Lock now hides every item; the master password opens the vault again", Checked(LockNow)),
            new E2EStep("vault-wrong", Area, "Wrong passwords wait longer each time, also after Bastion restarts", Checked(WrongPasswords)),
            new E2EStep("vault-idle", Area, "The vault locks after a minute without input", Checked(IdleLock)),
            new E2EStep("vault-windows-lock", Area, "Locking Windows locks the vault", Checked(WindowsLock)) { Limit = TimeSpan.FromMinutes(8) },
            new E2EStep("vault-change-password", Area, "Changing the master password keeps the items' bytes; only the new password opens it", Checked(ChangePassword)),
            new E2EStep("vault-recovery", Area, "The recovery key opens the vault and sets a new master password", Checked(RecoveryKeyUnlock)),
            new E2EStep("vault-backups", Area, "At most 10 backups, restoring one brings back that version, and a link in the backups folder is not followed", Checked(Backups)) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("vault-export-import", Area, "An encrypted export, imported into a new vault, holds every item and attachment", Checked(ExportImport)) { Limit = TimeSpan.FromMinutes(15) },
            new E2EStep("vault-plain-export", Area, "One item exported as plain text after the warning", Checked(PlainExport)),
            new E2EStep("vault-capture", Area, "Screen captures leave the window out while the vault shows", Checked(ScreenCapture)),
            new E2EStep("vault-expiry", Area, "A token due in 6 days and a certificate due tomorrow: the banner, badges and Home card", Checked(Expiry)),
            new E2EStep("vault-exposed", Area, "Exposed secrets in Desktop, Documents and Downloads: Ignore, Move to vault, and links left alone", Checked(ExposedSecrets)) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("vault-history", Area, "History lists the vault's actions by item title only", Checked(HistoryRows)),
        ];
    }

    /// <summary>
    /// The current master password, for the personal steps that follow.
    /// </summary>
    public static string? MasterPassword()
    {
        return masterPassword;
    }

    /// <summary>
    /// For the setup steps: the vault this run of the runner made, or a new one when there is
    /// none it knows the password of. Returns the master password.
    /// </summary>
    public static string EnsureVault(StepContext context, string exe)
    {
        if (masterPassword != null && File.Exists(PersonalFolders.VaultFile()))
            return masterPassword;

        context.CloseApp();
        PersonalFolders.Clear();
        masterPassword = NewPassword();
        BastionApp app = context.StartAppFrom(exe);
        app.Navigate("NavVault");
        recoveryKey = CreateNewVault(context, app, masterPassword, Path.Join(WorkFolder(context), "recovery-key.txt"));
        context.Check(File.Exists(PersonalFolders.VaultFile()), $"{PersonalFolders.VaultFile()} was not written.");
        context.Pass("a new vault for the setup steps");
        return masterPassword;
    }

    /// <summary>
    /// The master password of the vault this run made; skips the step when there is none.
    /// </summary>
    public static string EnsureVaultPassword(StepContext context)
    {
        return Password(context);
    }

    /// <summary>
    /// Starts Bastion (the installed copy when there is one) on the Vault page.
    /// </summary>
    public static BastionApp Open(StepContext context)
    {
        BastionApp app = BastionInstall.IsInstalled() ? context.StartAppFrom(BastionInstall.AppExe()) : context.StartApp();
        app.Navigate("NavVault");
        return app;
    }

    /// <summary>
    /// Opens the vault with the master password when it is locked, waiting out any delay
    /// left from wrong passwords.
    /// </summary>
    public static void Unlock(StepContext context, BastionApp app, string password)
    {
        TryPassword(app, password);
        app.Find("VaultLockNow", CreateWait);
        context.Pass("the vault is open");
    }

    /// <summary>
    /// Types the password and clicks Unlock once the button is ready: it stays off while the
    /// box is empty and while a wait after wrong passwords runs.
    /// </summary>
    private static void TryPassword(BastionApp app, string password)
    {
        AutomationElement box = app.Find("VaultUnlockPassword", CreateWait);
        app.TypeSecret(box, password);
        app.WaitUntil(() => app.Find("VaultUnlock").IsEnabled, DelayWait, "the Unlock button to be ready");
        app.ClickId("VaultUnlock");
    }

    private static BastionApp Ready(StepContext context)
    {
        BastionApp app = context.HasApp ? context.App : Open(context);
        app.Navigate("NavVault");

        if (app.TryFind("VaultLockNow") == null)
            Unlock(context, app, Password(context));

        CloseSettings(app);
        ShowList(app);
        return app;
    }

    /// <summary>
    /// In a narrow window, which the guest's is, the open item has the width to itself:
    /// "Back to list" brings the list back.
    /// </summary>
    private static void ShowList(BastionApp app)
    {
        AutomationElement? back = app.TryFind("VaultBackToList");

        if (back == null)
            return;

        app.Click(back);
        app.Find("VaultItems", SaveWait);
    }

    private static string Password(StepContext context)
    {
        if (masterPassword == null)
            context.Skip("The vault was not created in this run of the runner.");

        return masterPassword!;
    }

    private static Func<StepContext, Task> Checked(Func<StepContext, Task> body)
    {
        return async context =>
        {
            NetworkWatch.Start();
            await body(context);
            AfterStep(context);
        };
    }

    /// <summary>
    /// The checks after every vault step: no secret in any file, every vault file the
    /// user's own, no network use.
    /// </summary>
    private static void AfterStep(StepContext context)
    {
        SecretSweep.Check(context);
        string user = PersonalFolders.UserSid();

        if (Directory.Exists(PersonalFolders.Vault()))
        {
            List<string> foreign = [];

            foreach (string file in Directory.EnumerateFiles(PersonalFolders.Vault(), "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                if (!string.Equals(PersonalFolders.Owner(file), user, StringComparison.OrdinalIgnoreCase))
                    foreign.Add(file);
            }

            context.Check(foreign.Count == 0, $"These vault files do not belong to the signed-in user: {string.Join(", ", foreign.Take(5))}");
            context.Pass("every vault file belongs to the signed-in user");
        }

        IReadOnlyList<string> connections = NetworkWatch.Take();
        context.Check(connections.Count == 0, $"Bastion used the network during the step: {string.Join("; ", connections)}");
        context.Pass("no Bastion process opened a network connection");
    }

    private static string WorkFolder(StepContext context)
    {
        string folder = context.Paths.WorkPath("vault");
        Directory.CreateDirectory(folder);
        Seed.GiveToUser(folder);
        return folder;
    }

    private static string Random(int length)
    {
        StringBuilder builder = new StringBuilder(length);

        for (int index = 0; index < length; index++)
            builder.Append(Letters[RandomNumberGenerator.GetInt32(Letters.Length)]);

        return builder.ToString();
    }

    private static string NewPassword()
    {
        return SecretSweep.Remember("Mp-" + Random(10) + "-" + Random(10) + "!");
    }

    private static bool Shows(BastionApp app, string text, AutomationElement? scope = null)
    {
        return app.Texts(scope).Any(shown => shown.Contains(text, StringComparison.Ordinal));
    }

    private static void ExpectShown(StepContext context, BastionApp app, string text, TimeSpan? timeout = null)
    {
        context.Eventually(() => Shows(app, text), timeout ?? SaveWait, $"'{text}' to show");
    }

    private static string Name(AutomationElement element)
    {
        return element.Properties.Name.ValueOrDefault ?? string.Empty;
    }

    private static bool GeneratorShown(BastionApp app)
    {
        return app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId("VaultGeneratedPassword"))) != null;
    }

    private static string ReadRecoveryKey(BastionApp app)
    {
        try
        {
            AutomationElement? shown = app.TryFind("VaultRecoveryKey");
            return shown == null ? string.Empty : Regex.Replace(Name(shown).Trim(), @"\s+", "-");
        }
        catch (Exception exception) when (exception is COMException or ElementNotAvailableException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The text of an info bar. The bar on the locked vault is rebuilt every second while it
    /// counts down; one replaced as it is read reads as empty, and the caller looks again.
    /// </summary>
    private static string InfoText(BastionApp app, string id)
    {
        try
        {
            AutomationElement? bar = app.TryFind(id);
            return bar == null ? string.Empty : string.Join(" ", app.Texts(bar));
        }
        catch (Exception exception) when (exception is COMException or ElementNotAvailableException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Clicks a dialog button without waiting for the dialog to close, for buttons that open
    /// a file picker first.
    /// </summary>
    private static void PressOnly(BastionApp app, AppDialog dialog, string buttonId)
    {
        app.Click(app.WaitFor(() => dialog.Element.FindFirstDescendant(condition => condition.ByAutomationId(buttonId)), null, $"the dialog button {buttonId}"));
    }

    private static void ClickMenuItem(BastionApp app, string buttonId, string itemId)
    {
        app.ClickId(buttonId);
        AutomationElement item = app.WaitFor(() => app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(itemId))), SaveWait, $"the menu item {itemId}");
        app.ClickMenuItem(item, itemId);
    }

    private static void OpenSettings(BastionApp app)
    {
        if (app.TryFind("VaultSettingsBack") == null)
            app.ClickId("VaultSettings");

        app.Find("VaultSettingsBack");
    }

    private static void CloseSettings(BastionApp app)
    {
        AutomationElement? back = app.TryFind("VaultSettingsBack");

        if (back != null)
        {
            app.Click(back);
            app.Find("VaultLockNow");
        }
    }

    private static List<string> Rows(BastionApp app)
    {
        ShowList(app);
        AutomationElement? list = app.TryFind("VaultItems");

        if (list == null)
            return [];

        List<string> names = [];

        foreach (AutomationElement row in list.FindAllDescendants(condition => condition.ByControlType(ControlType.ListItem)))
        {
            string name = Name(row);

            if (name.Length == 0)
                name = row.FindFirstChild() is AutomationElement child ? Name(child) : string.Empty;

            if (name.Length > 0)
                names.Add(name);
        }

        return names;
    }

    private static void Select(StepContext context, BastionApp app, string title)
    {
        ShowList(app);
        AutomationElement list = app.Find("VaultItems", SaveWait);
        AutomationElement row = app.WaitFor(() => list.FindAllDescendants(condition => condition.ByControlType(ControlType.ListItem)).FirstOrDefault(item => string.Equals(Name(item), title, StringComparison.Ordinal) || (item.FindFirstChild() is AutomationElement child && string.Equals(Name(child), title, StringComparison.Ordinal))), SaveWait, $"the row '{title}'");
        app.Click(row);
        context.Eventually(() => app.TryFind("VaultDetailTitle") is AutomationElement shown && string.Equals(Name(shown), title, StringComparison.Ordinal), SaveWait, $"{title} to show on the right");
    }

    private static void StartItem(BastionApp app, string menuId)
    {
        ClickMenuItem(app, app.TryFind("VaultAddItem") != null ? "VaultAddItem" : "VaultEmptyAddItem", menuId);
        app.Find("VaultItemTitle", SaveWait);
    }

    private static void Save(StepContext context, BastionApp app, string title, TimeSpan? wait = null)
    {
        app.ClickId("VaultEditorSave");
        app.WaitUntil(() => app.TryFind("VaultEditorSave") == null || app.TryFind("VaultEditorError") != null, wait ?? SaveWait, "the editor to save");
        context.Check(app.TryFind("VaultEditorSave") == null, $"The editor refused to save {title}: {InfoText(app, "VaultEditorError")}");
        context.Eventually(() => Rows(app).Contains(title, StringComparer.Ordinal), SaveWait, $"{title} in the list");
    }

    /// <summary>
    /// The create screen: types the password twice, creates the vault, saves the recovery
    /// key as a file and opens the new vault. Returns the recovery key.
    /// </summary>
    private static string CreateNewVault(StepContext context, BastionApp app, string password, string keyFile)
    {
        app.TypeSecret(app.Find("VaultNewPassword", CreateWait), password);
        app.TypeSecret(app.Find("VaultConfirmPassword"), password);
        app.ClickId("VaultCreate");
        return SaveRecoveryKey(context, app, keyFile);
    }

    private static string SaveRecoveryKey(StepContext context, BastionApp app, string keyFile)
    {
        // The key's text block can be replaced while the screen changes, so it is read again
        // until it holds a whole key.
        string key = string.Empty;
        context.Eventually(() => Regex.IsMatch(key = ReadRecoveryKey(app), RecoveryKeyPattern), CreateWait, "a recovery key of eight groups of four letters and digits");
        SecretSweep.Remember(key);
        SecretSweep.Remember(key.Replace("-", string.Empty, StringComparison.Ordinal));
        SecretSweep.Remember(key[..19]);
        SecretSweep.Remember(key[20..]);

        Seed.Remove(keyFile);
        app.ClickId("VaultSaveRecoveryKey");
        FilePicker.Choose(app, keyFile);
        context.Eventually(() => File.Exists(keyFile), SaveWait, "the recovery key file");
        string saved = Regex.Replace(File.ReadAllText(keyFile), "[^A-Za-z0-9]", string.Empty);
        context.Check(saved.Contains(key.Replace("-", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal), "The saved recovery key file does not hold the key shown.");
        context.Pass("the recovery key was saved as a file");

        app.SetToggle(app.Find("VaultRecoverySaved"), true);
        app.ClickId("VaultOpenNewVault");
        app.Find("VaultLockNow", CreateWait);
        return key;
    }

    private static int LongestPrintableRun(byte[] bytes)
    {
        int longest = 0;
        int run = 0;

        foreach (byte value in bytes)
        {
            run = value >= 0x20 && value < 0x7F ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return longest;
    }

    private static string Hash(string path)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static Dictionary<string, string> Attachments()
    {
        if (!Directory.Exists(PersonalFolders.Attachments()))
            return [];

        return Directory.EnumerateFiles(PersonalFolders.Attachments()).ToDictionary(file => Path.GetFileName(file), Hash, StringComparer.OrdinalIgnoreCase);
    }

    private static long PrivateBytes(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return process.PrivateMemorySize64;
        }
        catch (ArgumentException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Runs the action while it samples Bastion's private memory, and returns the most it
    /// grew above where it started.
    /// </summary>
    private static long PeakGrowth(int processId, Action action)
    {
        long start = PrivateBytes(processId);
        long peak = start;
        using CancellationTokenSource stop = new CancellationTokenSource();
        Task sampler = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                peak = Math.Max(peak, PrivateBytes(processId));
                Thread.Sleep(200);
            }
        });

        try
        {
            action();
        }
        finally
        {
            stop.Cancel();
            sampler.Wait();
        }

        return peak - start;
    }

    private static string? Generation(string path)
    {
        Match match = Regex.Match(Path.GetFileName(path), @"^vault-(\d+)\.bastion$");
        return match.Success ? match.Groups[1].Value : null;
    }

    private static List<string> BackupFiles()
    {
        if (!Directory.Exists(PersonalFolders.Backups()))
            return [];

        return Directory.EnumerateFiles(PersonalFolders.Backups(), "*.bastion", new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint }).Where(file => Generation(file) != null).ToList();
    }

    private static long NewestGeneration()
    {
        return BackupFiles().Select(file => long.Parse(Generation(file)!, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();
    }

    private static string SaveAttachment(StepContext context, BastionApp app, string target, TimeSpan wait)
    {
        Seed.Remove(target);
        app.ClickId("VaultSaveAttachment");
        FilePicker.Choose(app, target);
        context.Eventually(() => File.Exists(target) && !IsBeingWritten(target), wait, $"{Path.GetFileName(target)} to be saved");
        return target;
    }

    private static bool IsBeingWritten(string path)
    {
        try
        {
            using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static Task CreateVault(StepContext context)
    {
        context.CloseApp();
        PersonalFolders.Clear();
        string folder = WorkFolder(context);
        masterPassword = NewPassword();
        BastionApp app = Open(context);

        AutomationElement first = app.Find("VaultNewPassword", CreateWait);
        app.TypeSecret(first, "Short-pass1");
        context.Eventually(() => Shows(app, context.Text("Vault_StrengthTooShort")) || Shows(app, context.Text("Vault_PasswordTooShort", 12)), SaveWait, "the meter to call an 11-character password too short");
        app.TypeSecret(first, masterPassword);
        context.Eventually(() => Shows(app, context.Text("Vault_StrengthStrong")) || Shows(app, context.Text("Vault_StrengthGood")), SaveWait, "the meter to call the password good or strong");

        app.TypeSecret(app.Find("VaultConfirmPassword"), masterPassword + "x");
        Thread.Sleep(500);
        context.Check(!app.Find("VaultCreate").IsEnabled || Shows(app, context.Text("Vault_PasswordsDiffer")), "Create vault can be pressed although the two passwords differ.");
        app.Click(app.Find("VaultCreate"));
        Thread.Sleep(1000);
        context.Check(!File.Exists(PersonalFolders.VaultFile()) && app.TryFind("VaultRecoveryKey") == null, "A vault was created although the two passwords differ.");
        context.Pass("a confirmation that differs does not create the vault");

        app.TypeSecret(app.Find("VaultConfirmPassword"), masterPassword);
        app.ClickId("VaultCreate");
        recoveryKey = SaveRecoveryKey(context, app, Path.Join(folder, "recovery-key.txt"));

        context.Check(File.Exists(PersonalFolders.VaultFile()), $"{PersonalFolders.VaultFile()} was not written.");
        byte[] bytes = File.ReadAllBytes(PersonalFolders.VaultFile());
        context.Equal("BSTV", Encoding.ASCII.GetString(bytes, 0, 4), "the vault file's first bytes");
        int run = LongestPrintableRun(bytes.AsSpan(4).ToArray());
        context.Check(run < LongestReadableRun, $"The vault file holds {run} readable characters in a row.");
        context.Pass($"the vault file ({bytes.Length} bytes) has nothing readable in it");
        return Task.CompletedTask;
    }

    private static string AllHint(BastionApp app)
    {
        return Name(app.Find("VaultExpiryHint"));
    }

    private static Task AddItems(StepContext context)
    {
        BastionApp app = Ready(context);
        string folder = WorkFolder(context);

        context.Note("a password");
        mailPassword = SecretSweep.Remember("Pw-" + Random(18));
        StartItem(app, "VaultAddPassword");
        app.Type(app.Find("VaultItemTitle"), MailTitle);
        app.Type(app.Find("VaultUsername"), "e2e.user");
        app.TypeSecret(app.Find("VaultPassword"), mailPassword);
        app.Type(app.Find("VaultWebsite"), "https://mail.example.test");
        app.Type(app.Find("VaultTagsBelow"), "work, e2e");
        Save(context, app, MailTitle);

        context.Note("an access token due in 6 days");
        string token = SecretSweep.Remember("gh" + "p_" + Random(36));
        StartItem(app, "VaultAddToken");
        app.Type(app.Find("VaultItemTitle"), TokenTitle);
        app.Type(app.Find("VaultService"), "GitHub");
        app.TypeSecret(app.Find("VaultToken"), token);
        app.Type(app.Find("VaultScopes"), "repo, workflow");
        context.Check(AllHint(app).Contains(context.Text("Vault_ExpiryNeverHint"), StringComparison.Ordinal), $"A new token does not start as never expiring: '{AllHint(app)}'.");
        app.Choose(app.Find("VaultExpiry"), context.Text("Vault_ExpiryOneYear"));
        context.Eventually(() => !AllHint(app).Contains(context.Text("Vault_ExpiryNeverHint"), StringComparison.Ordinal), SaveWait, "the hint to name the expiry date");
        app.Choose(app.Find("VaultExpiry"), context.Text("Vault_ExpiryNever"));
        context.Eventually(() => AllHint(app).Contains(context.Text("Vault_ExpiryNeverHint"), StringComparison.Ordinal), SaveWait, "the hint to say the token never expires");
        context.Pass("a token can be set to never expire");
        app.Choose(app.Find("VaultExpiry"), context.Text("Vault_ExpiryOnDate"));
        DatePicker.Choose(app, "VaultExpiresDate", DateTime.Today.AddDays(6));
        app.Type(app.Find("VaultTagsBelow"), "work");
        Save(context, app, TokenTitle);

        context.Note("a test certificate made here, due tomorrow");
        string pfxPassword = SecretSweep.Remember("Pfx-" + Random(14));
        string pfx = Path.Join(folder, "e2e-test.pfx");
        string thumbprint = TestCertificate.WritePfx(pfx, CertificateSubject, new DateTimeOffset(DateTime.Today.AddDays(1).AddHours(18)), pfxPassword);
        Seed.GiveToUser(pfx);
        StartItem(app, "VaultAddCertificate");
        app.Type(app.Find("VaultItemTitle"), CertificateTitle);
        app.ClickId("VaultChooseFile");
        FilePicker.Choose(app, pfx);
        app.TypeSecret(app.Find("VaultFilePassword"), pfxPassword);
        Save(context, app, CertificateTitle);
        Select(context, app, CertificateTitle);

        // The item view names each value by its label, so its text never reaches UI Automation;
        // the edit form shows what was read from the file.
        app.ClickId("VaultEdit");
        context.Eventually(() => Name(app.Find("VaultCertificateSubject")).Contains(CertificateSubject, StringComparison.Ordinal), SaveWait, "the certificate's subject");
        string shownThumbprint = Regex.Replace(Name(app.Find("VaultCertificateThumbprint")), "[^0-9A-Fa-f]", string.Empty);
        context.Equal(thumbprint.ToUpperInvariant(), shownThumbprint.ToUpperInvariant(), "the thumbprint shown");
        app.ClickId("VaultEditorCancel");
        context.Check(!TestCertificate.IsInAnyStore(thumbprint), "The test certificate was installed into a Windows certificate store.");
        context.Pass("the certificate was read without installing it");

        context.Note("a secure note");
        string note = SecretSweep.Remember("Note-" + Random(24));
        StartItem(app, "VaultAddNote");
        app.Type(app.Find("VaultItemTitle"), NoteTitle);
        app.TypeSecret(app.Find("VaultNote"), note);
        Save(context, app, NoteTitle);

        context.Note("a file");
        fileContent = SecretSweep.Remember("FileBody-" + Random(30));
        string file = Seed.Text(Path.Join(folder, "e2e-file.txt"), fileContent);
        Seed.GiveToUser(file);
        StartItem(app, "VaultAddFile");
        app.Type(app.Find("VaultItemTitle"), FileTitle);
        app.ClickId("VaultChooseFile");
        FilePicker.Choose(app, file);
        Save(context, app, FileTitle);

        context.Equal(5, Rows(app).Count, "items in the list");
        context.Check(Attachments().Count >= 2, $"Expected the certificate and the file in {PersonalFolders.Attachments()}, found {Attachments().Count} files.");
        context.Check(!SecretSweep.AnyIn(app.Texts()), "A secret is shown as text in the window.");
        context.Pass("every secret is masked in the window");
        return Task.CompletedTask;
    }

    private static Task CopyAndClear(StepContext context)
    {
        ClipboardProbe.EnableHistory();
        Thread.Sleep(TimeSpan.FromSeconds(2));
        BastionApp app = Ready(context);
        OpenSettings(app);
        app.Choose(app.Find("VaultClipboardClear"), context.Text("Vault_AfterSeconds", ClipboardSeconds));
        CloseSettings(app);
        Select(context, app, MailTitle);

        context.Note("copy the password");
        app.Click(app.Find("VaultCopy", context.Text("Vault_FieldPassword")));
        ExpectShown(context, app, context.Text("Vault_Copied", ClipboardSeconds));
        context.Check(string.Equals(ClipboardProbe.Text(), mailPassword, StringComparison.Ordinal), "The clipboard does not hold the copied password.");
        context.Check(ClipboardProbe.IsKeptPrivate(), "The copied value is not marked to stay out of clipboard history and the cloud clipboard.");
        context.Pass("the copy is marked to stay out of clipboard history and the cloud clipboard");
        IReadOnlyList<string>? history = ClipboardProbe.History();

        if (history == null)
        {
            context.Note("Windows did not let the runner read clipboard history; the marks above are what keeps it out");
        }
        else
        {
            context.Check(!history.Any(entry => string.Equals(entry, mailPassword, StringComparison.Ordinal)), "The copied password is in clipboard history.");
            context.Pass($"the password is not among the {history.Count} entries in clipboard history");
        }

        context.Eventually(() => !string.Equals(ClipboardProbe.Text(), mailPassword, StringComparison.Ordinal), TimeSpan.FromSeconds(ClipboardSeconds + 15), "the clipboard to be cleared");

        context.Note("copy again, then copy something else");
        string other = "Copied by the E2E runner " + Random(6);
        app.Click(app.Find("VaultCopy", context.Text("Vault_FieldPassword")));
        context.Eventually(() => string.Equals(ClipboardProbe.Text(), mailPassword, StringComparison.Ordinal), SaveWait, "the password on the clipboard");
        ClipboardProbe.SetText(other);
        Thread.Sleep(TimeSpan.FromSeconds(ClipboardSeconds + 8));
        context.Equal(other, ClipboardProbe.Text(), "the clipboard after the clear time");
        ClipboardProbe.SetText(string.Empty);
        context.Check(!SecretSweep.AnyIn(app.Texts()), "A secret is shown as text in the window.");
        return Task.CompletedTask;
    }

    private static Task LargeAttachment(StepContext context)
    {
        BastionApp app = Ready(context);
        string folder = WorkFolder(context);
        string large = Seed.File(Path.Join(folder, "e2e-large.bin"), LargeMegabytes);
        Seed.GiveToUser(large);
        string original = Hash(large);

        StartItem(app, "VaultAddFile");
        app.Type(app.Find("VaultItemTitle"), LargeTitle);
        long encrypting = PeakGrowth(app.ProcessId, () =>
        {
            app.ClickId("VaultChooseFile");
            FilePicker.Choose(app, large);
            Save(context, app, LargeTitle, LargeWait);
        });
        context.Check(encrypting < LargeMemoryLimit, $"Bastion's memory grew by {encrypting / 1048576} MB while encrypting a {LargeMegabytes} MB file.");
        context.Pass($"memory grew by {encrypting / 1048576} MB while encrypting {LargeMegabytes} MB");

        Select(context, app, LargeTitle);
        string saved = Path.Join(folder, "e2e-large-saved.bin");
        long decrypting = PeakGrowth(app.ProcessId, () => SaveAttachment(context, app, saved, LargeWait));
        context.Check(decrypting < LargeMemoryLimit, $"Bastion's memory grew by {decrypting / 1048576} MB while saving the {LargeMegabytes} MB attachment.");
        context.Equal(original, Hash(saved), "the saved copy's SHA-256");
        Seed.Remove(saved);
        Seed.Remove(large);
        return Task.CompletedTask;
    }

    private static Task SearchAndFilter(StepContext context)
    {
        BastionApp app = Ready(context);
        AutomationElement search = app.Find("VaultSearch");

        app.Type(search, "Deploy");
        context.Eventually(() => Rows(app).SequenceEqual([TokenTitle]), SaveWait, "only the token to match 'Deploy'");
        app.Type(search, string.Empty);
        context.Eventually(() => Rows(app).Count >= 6, SaveWait, "every item back");

        app.Choose(app.Find("VaultTypeFilter"), context.Text("Vault_TypesNote"));
        context.Eventually(() => Rows(app).SequenceEqual([NoteTitle]), SaveWait, "only the note under Secure notes");
        app.Choose(app.Find("VaultTypeFilter"), context.Text("Vault_AllTypes"));

        app.Choose(app.Find("VaultTagFilter"), "e2e");
        context.Eventually(() => Rows(app).SequenceEqual([MailTitle]), SaveWait, "only the mail item under the tag e2e");
        app.Choose(app.Find("VaultTagFilter"), context.Text("Vault_AllTags"));

        Select(context, app, NoteTitle);
        app.ClickId("VaultToggleFavourite");
        ShowList(app);
        AutomationElement favourites = app.Find("VaultFavouritesOnly");
        app.SetToggle(favourites, true);
        context.Eventually(() => Rows(app).SequenceEqual([NoteTitle]), SaveWait, "only the favourite");
        app.SetToggle(favourites, false);
        context.Eventually(() => Rows(app).Count >= 6, SaveWait, "every item back");
        return Task.CompletedTask;
    }

    private static Task EditGenerateQuickAdd(StepContext context)
    {
        BastionApp app = Ready(context);

        context.Note("edit the password");
        Select(context, app, MailTitle);
        app.ClickId("VaultEdit");
        mailPassword = SecretSweep.Remember("Pw-" + Random(18));
        app.TypeSecret(app.Find("VaultPassword", SaveWait), mailPassword);
        Save(context, app, MailTitle);
        Select(context, app, MailTitle);
        ExpectShown(context, app, context.Text("Vault_EarlierPasswords"));
        app.Find("VaultShowEarlier");
        context.Pass("the earlier password is kept in the item's history");

        context.Note("the password generator");
        StartItem(app, "VaultAddPassword");
        app.Type(app.Find("VaultItemTitle"), GeneratedTitle);
        AutomationElement generated = app.ClickToShow("VaultGeneratePassword", "VaultGeneratedPassword", SaveWait, "the generated password");
        string value = SecretSweep.Remember(Name(generated));
        context.Check(value.Length >= 16, $"The generated password has only {value.Length} characters.");
        app.Click(app.WaitFor(() => app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId("VaultUseGeneratedPassword"))), SaveWait, "Use this password"));
        Save(context, app, GeneratedTitle);
        context.Pass($"a {value.Length}-character password was generated and saved");

        context.Note("Quick add a pasted token");
        string pasted = SecretSweep.Remember("glp" + "at-" + Random(24));
        app.ClickId(app.TryFind("VaultQuickAdd") != null ? "VaultQuickAdd" : "VaultEmptyQuickAdd");
        AppDialog dialog = app.WaitForDialog();
        app.TypeSecret(app.Find("VaultQuickAddText"), pasted);
        string tokenHint = context.Text("Vault_QuickAddHintToken", "\u0001", "\u0001").Split('\u0001')[0];
        context.Eventually(() => Name(app.Find("VaultQuickAddHint")).StartsWith(tokenHint, StringComparison.Ordinal), SaveWait, "the hint to call it an access token");
        context.Check(app.SelectedOption(app.Find("VaultQuickAddType")).Contains(context.Text("Vault_TypeToken"), StringComparison.OrdinalIgnoreCase), $"Quick add suggests '{app.SelectedOption(app.Find("VaultQuickAddType"))}' for a token.");
        app.Type(app.Find("VaultQuickAddTitle"), QuickTitle);
        dialog.Confirm();
        app.Find("VaultEditorSave", SaveWait);
        Save(context, app, QuickTitle);
        context.Pass("Quick add suggested an access token and saved it");
        return Task.CompletedTask;
    }

    private static Task LockNow(StepContext context)
    {
        BastionApp app = Ready(context);
        app.ClickId("VaultLockNow");
        app.Find("VaultUnlockPassword", SaveWait);
        IReadOnlyList<string> texts = app.Texts();
        context.Check(!texts.Any(text => text.Contains("E2E ", StringComparison.Ordinal)), "An item title still shows while the vault is locked.");
        context.Pass("nothing of the vault shows while it is locked");
        Unlock(context, app, Password(context));
        context.Check(Rows(app).Contains(MailTitle, StringComparer.Ordinal), "The items are not back after unlocking.");
        return Task.CompletedTask;
    }

    /// <summary>
    /// The seconds the unlock screen asks to wait, from its message or its button. Both
    /// count down, so the caller samples them.
    /// </summary>
    private static int? ShownDelay(StepContext context, BastionApp app)
    {
        string text = InfoText(app, "VaultUnlockError") + " " + (app.TryFind("VaultUnlock") is AutomationElement button ? Name(button) : string.Empty);

        foreach (string key in new[] { "Vault_WrongPasswordOne", "Vault_TryAgainInOne" })
        {
            if (text.Contains(context.Text(key), StringComparison.Ordinal))
                return 1;
        }

        foreach (string key in new[] { "Vault_WrongPassword", "Vault_TryAgainIn", "Vault_UnlockWaiting" })
        {
            string pattern = Regex.Escape(context.Text(key, "\u0001")).Replace("\u0001", @"(\d+)", StringComparison.Ordinal);
            Match match = Regex.Match(text, pattern);

            if (match.Success)
                return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        return null;
    }

    /// <summary>
    /// The longest wait shown in the seconds after a try, read ten times a second.
    /// </summary>
    private static int LongestShownDelay(StepContext context, BastionApp app)
    {
        int longest = 0;
        Stopwatch watch = Stopwatch.StartNew();

        while (watch.Elapsed < TimeSpan.FromSeconds(4))
        {
            longest = Math.Max(longest, ShownDelay(context, app) ?? 0);
            Thread.Sleep(100);
        }

        return longest;
    }

    private static bool IsRefused(StepContext context, BastionApp app)
    {
        return ShownDelay(context, app) != null || InfoText(app, "VaultUnlockError").Contains(context.Text("Vault_WrongPasswordReady"), StringComparison.Ordinal);
    }

    private static Task WrongPasswords(StepContext context)
    {
        BastionApp app = Ready(context);
        app.ClickId("VaultLockNow");
        List<int> delays = [];

        for (int attempt = 1; attempt <= WrongAttempts; attempt++)
        {
            TryPassword(app, "Wrong-" + Random(12));
            context.Eventually(() => IsRefused(context, app), SaveWait, $"wrong password {attempt} to be refused");
            delays.Add(LongestShownDelay(context, app));
        }

        context.Note($"waits after each wrong password: {string.Join(", ", delays)} s");

        for (int index = 1; index < delays.Count; index++)
            context.Check(delays[index] > delays[index - 1], $"The wait did not grow: {string.Join(", ", delays)} s.");

        context.Pass($"the wait grew: {string.Join(", ", delays)} s");

        context.Note("restart Bastion during the wait");
        app = Open(context);
        AutomationElement unlock = app.Find("VaultUnlock", CreateWait);

        app.TypeSecret(app.Find("VaultUnlockPassword"), Password(context));
        Thread.Sleep(500);

        if (unlock.IsEnabled)
        {
            app.ClickId("VaultUnlock");
            context.Eventually(() => ShownDelay(context, app) != null || app.TryFind("VaultLockNow") != null, SaveWait, "the unlock screen to ask to wait");
            context.Check(app.TryFind("VaultLockNow") == null, "The vault opened during the wait after Bastion restarted.");
        }
        else
        {
            context.Check(ShownDelay(context, app) != null, "The Unlock button is off after the restart but shows no wait.");
        }

        context.Pass($"the wait is still there after Bastion restarted ({ShownDelay(context, app)} s left)");
        Unlock(context, app, Password(context));
        return Task.CompletedTask;
    }

    private static Task IdleLock(StepContext context)
    {
        BastionApp app = Ready(context);
        OpenSettings(app);
        app.Choose(app.Find("VaultAutoLock"), context.Text("Vault_AfterOneMinute"));
        CloseSettings(app);
        Stopwatch idle = Stopwatch.StartNew();
        context.Note("no input for a minute");
        context.Eventually(() => app.TryFind("VaultUnlockPassword") != null, IdleWait, "the vault to lock itself");
        context.Check(idle.Elapsed >= TimeSpan.FromSeconds(55), $"The vault locked after only {idle.Elapsed.TotalSeconds:0} s.");
        context.Pass($"the vault locked after {idle.Elapsed.TotalSeconds:0} s without input");

        Unlock(context, app, Password(context));
        OpenSettings(app);
        app.Choose(app.Find("VaultAutoLock"), context.Text("Vault_AfterMinutes", 5));
        CloseSettings(app);
        return Task.CompletedTask;
    }

    private static Task WindowsLock(StepContext context)
    {
        BastionApp app = Ready(context);
        OpenSettings(app);
        app.SetToggle(app.Find("VaultLockWithWindows"), true);
        CloseSettings(app);

        context.Note("lock Windows");
        SessionLock.Lock();
        context.Eventually(SessionLock.IsLocked, TimeSpan.FromSeconds(20), "Windows to lock");
        Thread.Sleep(TimeSpan.FromSeconds(3));
        context.AskHost("unlock", () => !SessionLock.IsLocked() && InputDesktop.IsDefault(), HostUnlockWait);
        Thread.Sleep(TimeSpan.FromSeconds(3));
        app.Find("VaultUnlockPassword", SaveWait);
        context.Pass("the vault was locked when Windows locked");
        Unlock(context, app, Password(context));
        return Task.CompletedTask;
    }

    private static Task ChangePassword(StepContext context)
    {
        BastionApp app = Ready(context);
        byte[] before = File.ReadAllBytes(PersonalFolders.VaultFile());
        Dictionary<string, string> attachments = Attachments();
        string old = Password(context);
        string changed = NewPassword();

        OpenSettings(app);
        app.ClickId("VaultChangePassword");
        AppDialog dialog = app.WaitForDialog();
        app.TypeSecret(app.Find("VaultCurrentPassword"), old);
        app.TypeSecret(app.Find("VaultChangeNewPassword"), changed);
        app.TypeSecret(app.Find("VaultChangeConfirmPassword"), changed);
        PressOnly(app, dialog, "PrimaryButton");
        app.WaitUntil(() => !app.HasDialog(), CreateWait, "the dialog to close");
        masterPassword = changed;
        context.Eventually(() => InfoText(app, "VaultSettingsStatus").Contains(context.Text("Vault_PasswordChanged"), StringComparison.Ordinal), SaveWait, "Master password changed");
        CloseSettings(app);

        // The format's own reader splits the file into its sealed parts without any key, so
        // each item's ciphertext before and after can be compared byte for byte.
        VaultDocument first = VaultDocument.Read(before);
        VaultDocument second = VaultDocument.Read(File.ReadAllBytes(PersonalFolders.VaultFile()));
        context.Check(first.Items.Count > 0, "The vault had no items to compare.");
        List<string> changedItems = first.Items.Where(pair => !second.Items.TryGetValue(pair.Key, out SealedItem? item) || !item.Sealed.AsSpan().SequenceEqual(pair.Value.Sealed)).Select(pair => pair.Key.ToString()).ToList();
        context.Check(changedItems.Count == 0, $"{changedItems.Count} of {first.Items.Count} items were encrypted again when the master password changed.");
        context.Check(!first.PasswordWrap.AsSpan().SequenceEqual(second.PasswordWrap), "The vault key was not wrapped again for the new password.");
        context.Pass($"all {first.Items.Count} items' encrypted bytes are unchanged; only the key's wrapping changed");
        Dictionary<string, string> now = Attachments();
        context.Check(attachments.All(pair => now.TryGetValue(pair.Key, out string? hash) && string.Equals(hash, pair.Value, StringComparison.Ordinal)), "An attachment file changed when the master password changed.");
        context.Pass($"the {attachments.Count} attachment files are unchanged");

        app.ClickId("VaultLockNow");
        TryPassword(app, old);
        context.Eventually(() => IsRefused(context, app), SaveWait, "the old password to be refused");
        context.Pass("the old password no longer opens the vault");
        Unlock(context, app, changed);
        return Task.CompletedTask;
    }

    private static Task RecoveryKeyUnlock(StepContext context)
    {
        if (recoveryKey == null)
            context.Skip("The vault was not created in this run of the runner.");

        BastionApp app = Ready(context);
        app.ClickId("VaultLockNow");
        app.Find("VaultUnlockPassword", SaveWait);
        app.ClickId("VaultForgot");
        AppDialog dialog = app.WaitForDialog();
        app.TypeSecret(app.Find("VaultRecoveryInput"), recoveryKey!);
        PressOnly(app, dialog, "PrimaryButton");
        app.WaitUntil(() => !app.HasDialog(), CreateWait, "the recovery key to be accepted");

        string reset = NewPassword();
        app.TypeSecret(app.Find("VaultNewPassword", SaveWait), reset);
        app.TypeSecret(app.Find("VaultConfirmPassword"), reset);
        app.ClickId("VaultSetNewPassword");
        masterPassword = reset;
        AutomationElement opened = app.WaitFor(() => app.TryFind("VaultLockNow") ?? app.TryFind("VaultRecoveryKey"), CreateWait, "the vault or a new recovery key");

        if (string.Equals(opened.Properties.AutomationId.ValueOrDefault, "VaultRecoveryKey", StringComparison.Ordinal))
            recoveryKey = SaveRecoveryKey(context, app, Path.Join(WorkFolder(context), "recovery-key-2.txt"));

        context.Pass("the recovery key opened the vault and set a new master password");
        app.ClickId("VaultLockNow");
        Unlock(context, app, reset);
        return Task.CompletedTask;
    }

    private static Task Backups(StepContext context)
    {
        BastionApp app = Ready(context);
        Directory.CreateDirectory(LinkTarget);
        string target = Seed.Text(Path.Join(LinkTarget, "backup-target.bin"), "The E2E runner's link target: Bastion must never change it.");
        Seed.GiveToUser(LinkTarget);
        string targetHash = Hash(target);
        Directory.CreateDirectory(PersonalFolders.Backups());
        string link = Path.Join(PersonalFolders.Backups(), "vault-0.bastion");
        Seed.Remove(link);
        File.CreateSymbolicLink(link, target);
        context.Note("a link to a file outside the vault is in the backups folder");

        OpenSettings(app);

        for (int turn = 0; turn < KeptBackups + 2; turn++)
        {
            long newest = NewestGeneration();
            app.ClickId("VaultBackUpNow");
            context.Eventually(() => NewestGeneration() > newest, SaveWait, $"backup {turn + 1}");
        }

        int kept = BackupFiles().Count;
        context.Check(kept <= KeptBackups, $"{kept} backups are kept; at most {KeptBackups} should be.");
        context.Pass($"{kept} backups are kept");
        context.Check(File.Exists(target) && string.Equals(Hash(target), targetHash, StringComparison.Ordinal), "The file the planted link points to was changed or deleted.");
        context.Pass("the link in the backups folder was not followed");
        Seed.Remove(link);

        CloseSettings(app);
        StartItem(app, "VaultAddNote");
        app.Type(app.Find("VaultItemTitle"), MarkerTitle);
        app.TypeSecret(app.Find("VaultNote"), SecretSweep.Remember("Marker-" + Random(16)));
        Save(context, app, MarkerTitle);

        OpenSettings(app);
        app.ClickId("VaultRestore");
        AppDialog dialog = app.WaitForDialog();
        AutomationElement choices = app.Find("VaultRestoreChoices");
        AutomationElement newestChoice = app.WaitFor(() => choices.FindAllDescendants(condition => condition.ByControlType(ControlType.RadioButton)).FirstOrDefault(), SaveWait, "the newest backup");
        app.Click(newestChoice);
        PressOnly(app, dialog, "PrimaryButton");
        app.WaitUntil(() => !app.HasDialog(), CreateWait, "the restore to finish");
        context.Eventually(() => InfoText(app, "VaultSettingsStatus").Contains(context.Text("Vault_Restored"), StringComparison.Ordinal), SaveWait, "Restored");
        CloseSettings(app);
        context.Eventually(() => !Rows(app).Contains(MarkerTitle, StringComparer.Ordinal) && Rows(app).Contains(MailTitle, StringComparer.Ordinal), SaveWait, "the version before the marker item");
        context.Pass("restoring the newest backup brought back the version before the last change");
        return Task.CompletedTask;
    }

    private static Task ExportImport(StepContext context)
    {
        BastionApp app = Ready(context);
        string folder = WorkFolder(context);
        string export = Path.Join(folder, "e2e-export.bastionvault");
        // The export is encrypted with the master password, which its dialog asks for.
        string exportPassword = Password(context);
        List<string> titles = Rows(app);
        Seed.Remove(export);

        OpenSettings(app);
        app.ClickId("VaultExport");
        AppDialog dialog = app.WaitForDialog();
        app.TypeSecret(app.Find("VaultExportPassword"), exportPassword);
        PressOnly(app, dialog, "PrimaryButton");
        FilePicker.Choose(app, export);
        app.WaitUntil(() => !app.HasDialog() || app.TryFind("VaultDialogError") != null, LargeWait, "the export to finish");
        context.Check(!app.HasDialog(), $"The export was refused: {InfoText(app, "VaultDialogError")}");
        context.Eventually(() => File.Exists(export) && !IsBeingWritten(export), LargeWait, "the export file");
        byte[] head = new byte[4];

        using (FileStream stream = File.OpenRead(export))
            stream.ReadExactly(head);

        context.Equal("BSTX", Encoding.ASCII.GetString(head), "the export's first bytes");
        IReadOnlyList<int> inExport = SecretSweep.FoundIn(export);
        context.Check(inExport.Count == 0, $"The encrypted export holds secrets {string.Join(", ", inExport)}.");
        context.Pass($"the export ({new FileInfo(export).Length / 1048576} MB) is one encrypted file");

        context.Note("move the vault aside and make a new one");
        context.CloseApp();
        string aside = PersonalFolders.Vault() + "-e2e-aside";
        Seed.Remove(aside);
        Directory.Move(PersonalFolders.Vault(), aside);
        string fresh = NewPassword();
        app = Open(context);
        recoveryKey = CreateNewVault(context, app, fresh, Path.Join(folder, "recovery-key-3.txt"));
        masterPassword = fresh;

        OpenSettings(app);
        app.ClickId("VaultImport");
        FilePicker.Choose(app, export);
        dialog = app.WaitForDialog();
        app.TypeSecret(app.Find("VaultImportPassword"), exportPassword);
        PressOnly(app, dialog, "PrimaryButton");
        app.WaitUntil(() => !app.HasDialog() || app.TryFind("VaultDialogError") != null, LargeWait, "the import to finish");
        context.Check(!app.HasDialog(), $"The import was refused: {InfoText(app, "VaultDialogError")}");
        context.Eventually(() => InfoText(app, "VaultSettingsStatus").Contains(context.Text("Vault_Imported", string.Empty).Trim().TrimEnd('.'), StringComparison.Ordinal), SaveWait, "Imported");
        CloseSettings(app);
        context.Eventually(() => titles.All(title => Rows(app).Contains(title, StringComparer.Ordinal)), SaveWait, "every exported item in the new vault");
        context.Pass($"the {titles.Count} items are in the new vault");

        Select(context, app, FileTitle);
        string saved = SaveAttachment(context, app, Path.Join(folder, "e2e-file-imported.txt"), SaveWait);
        context.Check(string.Equals(fileContent, File.ReadAllText(saved), StringComparison.Ordinal), "The imported file's content differs from the attached file.");
        context.Pass("the imported file's content matches the attached file");
        Seed.Remove(saved);
        Seed.Remove(aside);
        Seed.Remove(export);
        return Task.CompletedTask;
    }

    private static Task PlainExport(StepContext context)
    {
        BastionApp app = Ready(context);
        string target = Path.Join(WorkFolder(context), "e2e-plain.txt");
        Seed.Remove(target);
        Select(context, app, MailTitle);
        ClickMenuItem(app, "VaultMore", "VaultExportPlain");
        AppDialog dialog = app.WaitForDialog();
        context.Check(dialog.Shows(context.Text("Vault_PlainExportTitle", MailTitle)) || Shows(app, context.Text("Vault_PlainExportTitle", MailTitle)), "The plain export dialog does not warn about the item.");
        app.SetToggle(app.Find("VaultPlainExportUnderstood"), true);
        PressOnly(app, dialog, "PrimaryButton");
        FilePicker.Choose(app, target);
        context.Eventually(() => File.Exists(target) && !IsBeingWritten(target), SaveWait, "the plain export");
        context.Check(File.ReadAllText(target).Contains(mailPassword!, StringComparison.Ordinal), "The plain export does not hold the password.");
        context.Pass("the plain export holds the item after the warning");
        Seed.Remove(target);
        return Task.CompletedTask;
    }

    private static Rectangle WindowArea(BastionApp app)
    {
        Rectangle screen = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? app.Window.BoundingRectangle;
        return Rectangle.Intersect(app.Window.BoundingRectangle, screen);
    }

    private static Task ScreenCapture(StepContext context)
    {
        BastionApp app = Ready(context);
        IntPtr window = app.Window.Properties.NativeWindowHandle.ValueOrDefault;
        Rectangle area = WindowArea(app);

        app.Navigate("NavHome");
        Thread.Sleep(TimeSpan.FromSeconds(2));
        context.Check(!ScreenProbe.IsExcludedFromCapture(window), "The window is left out of captures on Home too.");
        using Bitmap home = ScreenProbe.Capture(area);

        app.Navigate("NavVault");
        Select(context, app, MailTitle);
        context.Eventually(() => ScreenProbe.IsExcludedFromCapture(window), SaveWait, "the window to be left out of captures");
        Thread.Sleep(TimeSpan.FromSeconds(1));
        using Bitmap vault = ScreenProbe.Capture(area);

        app.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Minimized);
        Thread.Sleep(TimeSpan.FromSeconds(2));
        using Bitmap behind = ScreenProbe.Capture(area);
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
        app.Window.SetForeground();
        Thread.Sleep(TimeSpan.FromSeconds(1));

        double againstBehind = ScreenProbe.Difference(vault, behind);
        double homeAgainstBehind = ScreenProbe.Difference(home, behind);
        context.Note($"capture differences: vault page against what is behind {againstBehind:P0}, Home against what is behind {homeAgainstBehind:P0}");
        context.Check(homeAgainstBehind > 0.2, "Home looks the same as the desktop behind the window, so the capture shows nothing.");
        context.Check(againstBehind < 0.05, $"A capture of the vault page differs from what is behind the window by {againstBehind:P0}; the window is in the capture.");
        context.Pass("a capture shows what is behind the window, not the vault");

        // A flyout can be a window of its own: the password generator shows a secret in one.
        Select(context, app, MailTitle);
        app.ClickId("VaultEdit");
        AutomationElement generated = app.ClickToShow("VaultGeneratePassword", "VaultGeneratedPassword", SaveWait, "the generated password");
        Rectangle secretArea = generated.BoundingRectangle;
        Thread.Sleep(TimeSpan.FromSeconds(1));
        using Bitmap flyout = ScreenProbe.Capture(secretArea);
        IReadOnlyList<string> over = ScreenProbe.WindowsOver(secretArea, window);
        Keyboard.Press(VirtualKeyShort.ESCAPE);
        Thread.Sleep(TimeSpan.FromMilliseconds(500));

        if (GeneratorShown(app))
        {
            context.Note("Escape left the password generator open; clicking outside it");
            app.ClickId("VaultItemTitle");
        }

        context.Eventually(() => !GeneratorShown(app), SaveWait, "the password generator to close");
        app.ClickId("VaultEditorCancel");
        context.Eventually(() => app.TryFind("VaultEditorCancel") == null, SaveWait, "the editor to close");
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Minimized);
        Thread.Sleep(TimeSpan.FromSeconds(2));
        using Bitmap behindFlyout = ScreenProbe.Capture(secretArea);
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
        app.Window.SetForeground();
        Thread.Sleep(TimeSpan.FromSeconds(1));

        double flyoutAgainstBehind = ScreenProbe.Difference(flyout, behindFlyout);
        context.Note($"capture difference where the generated password shows: {flyoutAgainstBehind:P0}");
        context.Note($"windows over the generated password, topmost first: {string.Join("; ", over)}");
        context.Check(flyoutAgainstBehind < 0.05, $"A capture of the password generator differs from what is behind it by {flyoutAgainstBehind:P0}; the generated password is in the capture.");
        context.Pass("a capture leaves out the password generator too");
        return Task.CompletedTask;
    }

    private static Task Expiry(StepContext context)
    {
        BastionApp app = Ready(context);
        app.Find("VaultExpiringBanner", SaveWait);
        ExpectShown(context, app, context.Text("Vault_BadgeInDays", 6));
        ExpectShown(context, app, context.Text("Vault_BadgeTomorrow"));
        context.Pass("the banner and the 6-day and tomorrow badges show");

        app.Navigate("NavHome");
        app.Find("HomeOpenVault", SaveWait);
        ExpectShown(context, app, TokenTitle);
        ExpectShown(context, app, CertificateTitle);
        context.Pass("Home's Expiring soon card lists both items");

        app.Navigate("NavVault");
        app.ClickId("VaultLockNow");
        app.Find("VaultUnlockPassword", SaveWait);
        app.Navigate("NavHome");
        ExpectShown(context, app, context.Text("Home_VaultLockedExpiring", 2));
        context.Check(!Shows(app, TokenTitle), "Home names a vault item while the vault is locked.");
        context.Pass("while locked, Home gives only the count");
        app.Navigate("NavVault");
        Unlock(context, app, Password(context));
        return Task.CompletedTask;
    }

    private static string KnownFolder(Environment.SpecialFolder folder)
    {
        return Environment.GetFolderPath(folder);
    }

    /// <summary>
    /// The button on the same row as the finding's place. A row's panel has no automation
    /// element of its own, so the button is matched to the place text by its height on the
    /// screen.
    /// </summary>
    private static AutomationElement? FindingButton(BastionApp app, string buttonId, string fileName)
    {
        AutomationElement? place = app.Window.FindAllDescendants(condition => condition.ByControlType(ControlType.Text)).FirstOrDefault(text => Name(text).Contains(fileName, StringComparison.OrdinalIgnoreCase));

        if (place == null)
            return null;

        Rectangle placeBounds = place.BoundingRectangle;
        int middle = placeBounds.Top + (placeBounds.Height / 2);
        return app.Window.FindAllDescendants(condition => condition.ByAutomationId(buttonId)).FirstOrDefault(button => button.BoundingRectangle.Top - 24 <= middle && button.BoundingRectangle.Bottom + 24 >= middle);
    }

    private static List<string> FindingPlaces(BastionApp app)
    {
        return app.Texts().Where(text => text.Contains('\\', StringComparison.Ordinal) || text.Contains(" \u00b7 ", StringComparison.Ordinal)).ToList();
    }

    private static Task ExposedSecrets(StepContext context)
    {
        BastionApp app = Ready(context);
        string desktop = KnownFolder(Environment.SpecialFolder.DesktopDirectory);
        string documents = KnownFolder(Environment.SpecialFolder.MyDocuments);
        string downloads = Path.Join(KnownFolder(Environment.SpecialFolder.UserProfile), "Downloads");

        string token = SecretSweep.Remember("gh" + "p_" + Random(36));
        string keyBody = SecretSweep.Remember(Random(64));
        string awsKey = SecretSweep.Remember("AK" + "IA" + Random(16).ToUpperInvariant().Replace('O', 'Q'));
        string header = "-----BEGIN " + "PRIVATE KEY-----";
        string footer = "-----END " + "PRIVATE KEY-----";

        string envFile = Seed.Text(Path.Join(desktop, "e2e-deploy.env"), $"# fake test value made by the E2E runner{Environment.NewLine}DEPLOY_TOKEN={token}{Environment.NewLine}");
        string pemFile = Seed.Text(Path.Join(documents, "e2e-fake.pem"), $"{header}{Environment.NewLine}{keyBody}{Environment.NewLine}{footer}{Environment.NewLine}");
        string ignoreFile = Seed.Text(Path.Join(downloads, "e2e-ignore.txt"), $"fake test value: {awsKey}{Environment.NewLine}");
        string pfxPassword = SecretSweep.Remember("Pfx-" + Random(14));
        string pfxFile = Path.Join(downloads, "e2e-fake.pfx");
        TestCertificate.WritePfx(pfxFile, "Bastion E2E Exposed", DateTimeOffset.Now.AddDays(90), pfxPassword);

        Directory.CreateDirectory(Path.Join(LinkTarget, "folder"));
        string linkedFile = Seed.Text(Path.Join(LinkTarget, "linked-target.pem"), $"{header}{Environment.NewLine}{SecretSweep.Remember(Random(64))}{Environment.NewLine}{footer}{Environment.NewLine}");
        string folderFile = Seed.Text(Path.Join(LinkTarget, "folder", "inside-linked-folder.pem"), $"{header}{Environment.NewLine}{SecretSweep.Remember(Random(64))}{Environment.NewLine}{footer}{Environment.NewLine}");
        Seed.GiveToUser(LinkTarget);
        string fileLink = Path.Join(desktop, "e2e-link.pem");
        string folderLink = Path.Join(desktop, "e2e-linked-folder");
        Seed.Remove(fileLink);
        Seed.Remove(folderLink);
        File.CreateSymbolicLink(fileLink, linkedFile);
        Seed.Junction(folderLink, Path.Join(LinkTarget, "folder"));
        string linkedHash = Hash(linkedFile);
        string folderHash = Hash(folderFile);
        context.Note("fake secrets seeded in Desktop, Documents and Downloads, with a file link and a folder junction on the Desktop");

        try
        {
            app.ClickId(app.TryFind("VaultExposedSecrets") != null ? "VaultExposedSecrets" : "VaultEmptyExposed");
            app.Find("ExposedSummary", ScanWait);
            string[] seeded = ["e2e-deploy.env", "e2e-fake.pem", "e2e-ignore.txt", "e2e-fake.pfx"];

            // The summary can show a moment before the list of findings fills in.
            context.Eventually(() => seeded.All(name => FindingPlaces(app).Any(place => place.Contains(name, StringComparison.OrdinalIgnoreCase))), SaveWait, "every seeded file among the findings");
            List<string> places = FindingPlaces(app);
            context.Note($"{places.Count} findings");

            foreach (string name in seeded)
                context.Check(places.Any(place => place.Contains(name, StringComparison.OrdinalIgnoreCase)), $"{name} is not among the findings.");

            context.Check(!places.Any(place => place.Contains("e2e-link", StringComparison.OrdinalIgnoreCase) || place.Contains("inside-linked-folder", StringComparison.OrdinalIgnoreCase) || place.Contains("linked-target", StringComparison.OrdinalIgnoreCase)), "The scan followed a link: a finding is reached through the planted link or junction.");
            context.Check(!SecretSweep.AnyIn(app.Texts()), "The exposed-secrets page shows a secret's value.");
            context.Pass("every seeded file is found by type and place, links are not followed, and no value shows");

            app.Click(app.WaitFor(() => FindingButton(app, "ExposedIgnore", "e2e-ignore.txt"), SaveWait, "Ignore for e2e-ignore.txt"));
            context.Eventually(() => FindingButton(app, "ExposedMove", "e2e-ignore.txt") == null, SaveWait, "the ignored finding to leave the list");
            context.Check(File.Exists(ignoreFile), "Ignore removed the file.");
            app.ClickId("ExposedScanAgain");
            app.Find("ExposedSummary", ScanWait);
            context.Eventually(() => FindingButton(app, "ExposedMove", "e2e-deploy.env") != null, ScanWait, "the scan to finish again");
            context.Check(FindingButton(app, "ExposedMove", "e2e-ignore.txt") == null, "An ignored finding came back after scanning again.");
            context.Pass("Ignore keeps the file and the finding stays away after scanning again");

            app.Click(FindingButton(app, "ExposedMove", "e2e-deploy.env")!);
            app.Find("ExposedMoved", SaveWait);
            app.Find("ExposedRegenerate", SaveWait);
            ExpectShown(context, app, context.Text("Exposed_Regenerate").Split('.')[0]);
            context.Eventually(() => !File.Exists(envFile), SaveWait, "the original .env file to be deleted");
            context.Pass("Move to vault took the token in, deleted the original and asks to regenerate it");

            app.Click(app.WaitFor(() => FindingButton(app, "ExposedMove", "e2e-fake.pem"), SaveWait, "Move for e2e-fake.pem"));
            context.Eventually(() => !File.Exists(pemFile), SaveWait, "the original .pem file to be deleted");
            context.Pass("Move to vault took the key file in and deleted the original");

            context.Check(File.Exists(linkedFile) && string.Equals(Hash(linkedFile), linkedHash, StringComparison.Ordinal), "The file behind the planted link was changed or deleted.");
            context.Check(File.Exists(folderFile) && string.Equals(Hash(folderFile), folderHash, StringComparison.Ordinal), "The file behind the planted junction was changed or deleted.");
            context.Pass("the files behind the link and the junction are untouched");

            app.ClickId("ExposedBack");
            app.Find("VaultLockNow", SaveWait);
        }
        finally
        {
            foreach (string path in new[] { fileLink, folderLink, envFile, pemFile, ignoreFile, pfxFile })
                Seed.Remove(path);
        }

        return Task.CompletedTask;
    }

    private static Task HistoryRows(StepContext context)
    {
        BastionApp app = Ready(context);
        app.Navigate("NavHistory");
        context.Eventually(() => Shows(app, MailTitle), SaveWait, "the vault's actions in History");
        IReadOnlyList<string> texts = app.TextsWhileScrolling(app.Window);
        context.Check(!SecretSweep.AnyIn(texts), "History shows a secret's value.");
        context.Pass($"History lists vault actions by title ({texts.Count(text => text.Contains("E2E ", StringComparison.Ordinal))} rows name an E2E item) and shows no value");
        app.Navigate("NavVault");
        return Task.CompletedTask;
    }
    #endregion
}
