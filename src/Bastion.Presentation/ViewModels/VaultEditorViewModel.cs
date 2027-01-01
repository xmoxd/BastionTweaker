using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The add and edit form for one vault item, shaped by its type: a password with the
/// password generator and strength meter, an access token with the token generator and
/// its dates, a certificate or key file read without installing anything, a secure note,
/// or a file encrypted in pieces while the form stays usable.
///
/// Flow: open with a type (and the item when editing) → the person fills in the form →
/// files are encrypted into the vault as soon as they are chosen → <see cref="Validate"/>
/// → <see cref="Apply"/> writes the values into the item, recording earlier values of
/// changed fields → the page saves it. Cancelling removes files encrypted for this form.
/// </summary>
public sealed partial class VaultEditorViewModel : ObservableObject, IDisposable
{
    #region Constants
    public const int CertificateReadLimit = 1024 * 1024;
    private const int DefaultPasswordLength = 20;
    private const int DefaultTokenBytes = 32;
    private const string IsoDate = "yyyy-MM-dd";
    private const int DaysInYear = 365;
    #endregion

    #region Static Fields
    /// <summary>
    /// The days behind the first entries of <see cref="ExpiryChoices"/>; after them come a
    /// date of one's own and Never.
    /// </summary>
    private static readonly int[] expiryDays = [7, 30, 60, 90, DaysInYear];
    private static readonly int expiryOnDate = expiryDays.Length;
    private static readonly int expiryNever = expiryDays.Length + 1;
    #endregion

    #region Fields
    private readonly VaultStore store;
    private readonly IFolderPicker files;
    private readonly DisplayFormatter formatter;
    private readonly TimeProvider timeProvider;
    private readonly Guid? itemId;
    private byte[]? certificateBytes;
    private string sourceFolder = string.Empty;
    private DateTimeOffset? expiresFromCertificate;
    private DateTimeOffset? validFromCertificate;
    private CancellationTokenSource? encrypting;
    private long progressShown;
    private readonly List<string> folderPaths = [string.Empty];
    private bool isSettingExpiry;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TagsText { get; set; } = string.Empty;

    /// <summary>
    /// The chosen entry of <see cref="FolderChoices"/>; 0 is No folder.
    /// </summary>
    [ObservableProperty]
    public partial int FolderIndex { get; set; }

    [ObservableProperty]
    public partial string NotesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsFavourite { get; set; }

    [ObservableProperty]
    public partial string Username { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int StrengthLevel { get; set; }

    [ObservableProperty]
    public partial string StrengthText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Website { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Service { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Token { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Scopes { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTimeOffset? CreatedDate { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset? ExpiresDate { get; set; }

    /// <summary>
    /// The chosen entry of <see cref="ExpiryChoices"/>. A token with no expiry date never
    /// expires, which is where a new one starts.
    /// </summary>
    [ObservableProperty]
    public partial int ExpiryIndex { get; set; } = expiryNever;

    [ObservableProperty]
    public partial string ExpiryHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Note { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double GeneratorLength { get; set; } = DefaultPasswordLength;

    [ObservableProperty]
    public partial bool GeneratorUppercase { get; set; } = true;

    [ObservableProperty]
    public partial bool GeneratorLowercase { get; set; } = true;

    [ObservableProperty]
    public partial bool GeneratorDigits { get; set; } = true;

    [ObservableProperty]
    public partial bool GeneratorSymbols { get; set; } = true;

    [ObservableProperty]
    public partial bool GeneratorAvoidLookAlikes { get; set; }

    [ObservableProperty]
    public partial string GeneratedPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int TokenFormatIndex { get; set; }

    [ObservableProperty]
    public partial double TokenBytes { get; set; } = DefaultTokenBytes;

    [ObservableProperty]
    public partial string TokenPrefix { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string GeneratedToken { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SourceName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SourceDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSource { get; set; }

    [ObservableProperty]
    public partial string FilePassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool NeedsFilePassword { get; set; }

    [ObservableProperty]
    public partial bool HasCertificateDetails { get; set; }

    [ObservableProperty]
    public partial string CertificateSubject { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CertificateIssuer { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CertificateExpires { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CertificateThumbprint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CertificateNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEncrypting { get; set; }

    [ObservableProperty]
    public partial double EncryptProgress { get; set; }

    [ObservableProperty]
    public partial string EncryptTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EncryptPercentText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EncryptDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public VaultItemType Type { get; }

    public bool IsNew
    {
        get
        {
            return itemId == null;
        }
    }

    public Guid? ItemId
    {
        get
        {
            return itemId;
        }
    }

    public string HeaderText { get; }

    public bool IsPassword
    {
        get
        {
            return Type == VaultItemType.Password;
        }
    }

    public bool IsAccessToken
    {
        get
        {
            return Type == VaultItemType.AccessToken;
        }
    }

    public bool IsCertificate
    {
        get
        {
            return Type == VaultItemType.Certificate;
        }
    }

    public bool IsSecureNote
    {
        get
        {
            return Type == VaultItemType.SecureNote;
        }
    }

    public bool IsFile
    {
        get
        {
            return Type == VaultItemType.File;
        }
    }

    public bool HasErrors
    {
        get
        {
            return ErrorText.Length > 0;
        }
    }

    public ObservableCollection<VaultCustomFieldViewModel> CustomFields { get; } = [];

    public ObservableCollection<VaultEditorAttachmentViewModel> Attachments { get; } = [];

    public IReadOnlyList<string> TokenFormats { get; }

    /// <summary>
    /// Figma: Vault - Access token, expiry choices.
    /// </summary>
    public IReadOnlyList<string> ExpiryChoices { get; }

    public bool IsExpiryOnDate
    {
        get
        {
            return ExpiryIndex == expiryOnDate;
        }
    }

    /// <summary>
    /// No folder, then every folder in the vault. Figma: Vault - Edit password, folder and
    /// backup codes.
    /// </summary>
    public IReadOnlyList<string> FolderChoices { get; }

    public string Folder
    {
        get
        {
            return folderPaths[Math.Clamp(FolderIndex, 0, folderPaths.Count - 1)];
        }
    }

    /// <summary>
    /// The certificate's expiry as read from the chosen file.
    /// </summary>
    public DateTimeOffset? CertificateExpiresAt
    {
        get
        {
            return expiresFromCertificate;
        }
    }

    /// <summary>
    /// Where progress updates are sent; the app sets it to its UI thread.
    /// </summary>
    public static Action<Action> Post { get; set; } = action => action();
    #endregion

    public VaultEditorViewModel(VaultItemType type, VaultItem? existing, VaultStore store, IFolderPicker files, DisplayFormatter formatter, TimeProvider timeProvider)
    {
        Type = type;
        this.store = store;
        this.files = files;
        this.formatter = formatter;
        this.timeProvider = timeProvider;
        itemId = existing?.Id;
        TokenFormats = [formatter.GetString(StringKeys.VaultTokenFormatHex), formatter.GetString(StringKeys.VaultTokenFormatBase64), formatter.GetString(StringKeys.VaultTokenFormatLetters)];
        ExpiryChoices = [.. expiryDays.Select(days => days == DaysInYear ? formatter.GetString(StringKeys.VaultExpiryOneYear) : formatter.Format(StringKeys.VaultExpiryInDays, days)), formatter.GetString(StringKeys.VaultExpiryOnDate), formatter.GetString(StringKeys.VaultExpiryNever)];
        UpdateExpiryHint();
        HeaderText = formatter.GetString(HeaderKey(type, existing == null));
        CertificateNote = formatter.GetString(StringKeys.VaultCertificateNothingInstalled);
        folderPaths.AddRange(store.Session?.Folders ?? []);
        FolderChoices = [formatter.GetString(StringKeys.VaultNoFolder), .. folderPaths.Skip(1).Select(VaultFolderList.Label)];

        if (existing != null)
        {
            Load(existing);
        }
        else if (type == VaultItemType.AccessToken)
        {
            CreatedDate = timeProvider.GetLocalNow().Date;
        }

        LoadBackupCodes(existing);
        RegeneratePassword();
        RegenerateToken();
        UpdateStrength();
    }

    #region Public Methods
    /// <summary>
    /// Fills the form from Quick add: the pasted text becomes the password, token, note
    /// or key file, as the chosen type needs.
    /// </summary>
    public void FillFromQuickAdd(string text, string title)
    {
        Title = title;

        switch (Type)
        {
            case VaultItemType.Password:
                Password = text.Trim();
                break;
            case VaultItemType.AccessToken:
                Token = text.Trim();
                break;
            case VaultItemType.Certificate:
                UseCertificateBytes(Encoding.UTF8.GetBytes(text), formatter.GetString(StringKeys.VaultPastedKeyFileName), string.Empty);
                break;
            default:
                Note = text;
                break;
        }
    }

    /// <summary>
    /// Puts a new item in a folder; a folder the vault does not hold leaves it at the top.
    /// </summary>
    public void SetFolder(string folder)
    {
        FolderIndex = Math.Max(0, folderPaths.FindIndex(path => VaultFolders.Comparer.Equals(path, folder)));
    }

    /// <summary>
    /// Fills the form with what the token's service is, for Quick add.
    /// </summary>
    public void SuggestService(string service)
    {
        if (string.IsNullOrWhiteSpace(Service))
            Service = service;
    }

    /// <summary>
    /// Checks the form. Returns false and sets <see cref="ErrorText"/> when something is
    /// missing.
    /// </summary>
    public bool Validate()
    {
        string? problem = Problem();
        ErrorText = problem ?? string.Empty;
        return problem == null;
    }

    /// <summary>
    /// Writes the form into the item. Changed field values are kept in the item's history.
    /// </summary>
    public void Apply(VaultItem item)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        item.Type = Type;
        item.Title = Title.Trim();
        item.Favourite = IsFavourite;
        item.Tags.Clear();
        item.Tags.AddRange(SplitTags(TagsText));
        item.Folder = Folder;
        item.Notes.Dispose();
        // A secure note's text is its "note" field, so earlier versions are kept as for any field.
        item.Notes = SecretText.FromString(IsSecureNote ? string.Empty : NotesText.Trim());

        switch (Type)
        {
            case VaultItemType.Password:
                SetText(item, VaultFieldNames.Username, Username, VaultFieldKind.Text, now);
                SetText(item, VaultFieldNames.Password, Password, VaultFieldKind.Secret, now);
                SetText(item, VaultFieldNames.Website, Website, VaultFieldKind.Url, now);
                item.ExpiresAt = null;
                break;
            case VaultItemType.AccessToken:
                SetText(item, VaultFieldNames.Service, Service, VaultFieldKind.Text, now);
                SetText(item, VaultFieldNames.Token, Token.Trim(), VaultFieldKind.Secret, now);
                SetText(item, VaultFieldNames.Scopes, Scopes, VaultFieldKind.Text, now);
                SetText(item, VaultFieldNames.Created, CreatedDate == null ? string.Empty : CreatedDate.Value.ToString(IsoDate, CultureInfo.InvariantCulture), VaultFieldKind.Date, now);
                item.ExpiresAt = ExpiresDate == null ? null : new DateTimeOffset(ExpiresDate.Value.Date.AddDays(1).AddTicks(-1), ExpiresDate.Value.Offset);
                break;
            case VaultItemType.Certificate:
                SetText(item, VaultFieldNames.Subject, CertificateSubject, VaultFieldKind.Text, now);
                SetText(item, VaultFieldNames.Issuer, CertificateIssuer, VaultFieldKind.Text, now);
                SetText(item, VaultFieldNames.Thumbprint, CertificateThumbprint, VaultFieldKind.Text, now);
                SetText(item, VaultFieldNames.Passphrase, FilePassword, VaultFieldKind.Secret, now);

                if (certificateBytes != null)
                {
                    item.ExpiresAt = expiresFromCertificate;
                    SetText(item, VaultFieldNames.ValidFrom, validFromCertificate == null ? string.Empty : validFromCertificate.Value.ToString(IsoDate, CultureInfo.InvariantCulture), VaultFieldKind.Date, now);
                }

                break;
            case VaultItemType.SecureNote:
                SetText(item, VaultFieldNames.Note, Note, VaultFieldKind.Multiline, now);
                break;
            default:
                break;
        }

        HashSet<string> customNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (VaultCustomFieldViewModel custom in CustomFields.Where(custom => custom.Name.Trim().Length > 0))
        {
            string name = custom.Name.Trim();
            customNames.Add(name);
            SetText(item, name, custom.Value, custom.IsSecret ? VaultFieldKind.Secret : VaultFieldKind.Text, now);
        }

        HashSet<string> known = KnownNames();

        foreach (VaultField gone in item.Fields.Where(field => !known.Contains(field.Name) && !customNames.Contains(field.Name) && field.Kind != VaultFieldKind.BackupCode).ToList())
            SetText(item, gone.Name, string.Empty, gone.Kind, now);

        ApplyBackupCodes(item, now);

        item.Fields.RemoveAll(field => field.Value.IsEmpty);
        item.Attachments.Clear();
        item.Attachments.AddRange(Attachments.Select(row => row.Attachment));
        item.UpdatedAt = now;
    }

    /// <summary>
    /// Removes files that were encrypted for this form and never saved.
    /// </summary>
    public void Discard()
    {
        encrypting?.Cancel();

        foreach (VaultEditorAttachmentViewModel row in Attachments.Where(row => row.IsNew))
            store.Storage.DeleteAttachment(row.Attachment.Id);
    }

    public void Dispose()
    {
        encrypting?.Cancel();
        encrypting?.Dispose();

        if (certificateBytes != null)
            CryptographicOperations.ZeroMemory(certificateBytes);

        certificateBytes = null;
        Password = string.Empty;
        Token = string.Empty;
        FilePassword = string.Empty;
        Note = string.Empty;
        GeneratedPassword = string.Empty;
        GeneratedToken = string.Empty;
    }

    /// <summary>
    /// Encrypts the chosen certificate or key file into the vault. Called by the page just
    /// before saving, since the file is read whole only when it is small.
    /// </summary>
    public async Task PrepareCertificateAsync(CancellationToken cancellationToken)
    {
        if (!IsCertificate || certificateBytes == null || Attachments.Count > 0)
            return;

        using MemoryStream source = new MemoryStream(certificateBytes, false);
        VaultAttachment attachment = await store.AddAttachmentAsync(source, SourceName, cancellationToken);
        Attachments.Add(new VaultEditorAttachmentViewModel(attachment, true, formatter.FormatItemSize(attachment.Length), RemoveAttachment));
    }
    #endregion

    #region Private Methods
    private void UpdateExpiryHint()
    {
        ExpiryHint = ExpiresDate == null ? formatter.GetString(StringKeys.VaultExpiryNeverHint) : formatter.Format(StringKeys.VaultExpiryDateHint, formatter.FormatLongDate(DateOnly.FromDateTime(ExpiresDate.Value.Date)));
    }

    private void Load(VaultItem item)
    {
        Title = item.Title;
        TagsText = string.Join(", ", item.Tags);
        SetFolder(item.Folder);
        IsFavourite = item.Favourite;
        string notes = Encoding.UTF8.GetString(item.Notes.Bytes);

        if (item.Type == VaultItemType.SecureNote)
        {
            Note = Read(item, VaultFieldNames.Note);
        }
        else
        {
            NotesText = notes;
        }

        Username = Read(item, VaultFieldNames.Username);
        Password = Read(item, VaultFieldNames.Password);
        Website = Read(item, VaultFieldNames.Website);
        Service = Read(item, VaultFieldNames.Service);
        Token = Read(item, VaultFieldNames.Token);
        Scopes = Read(item, VaultFieldNames.Scopes);
        FilePassword = Read(item, VaultFieldNames.Passphrase);
        CertificateSubject = Read(item, VaultFieldNames.Subject);
        CertificateIssuer = Read(item, VaultFieldNames.Issuer);
        CertificateThumbprint = Read(item, VaultFieldNames.Thumbprint);
        CertificateExpires = item.ExpiresAt == null ? string.Empty : formatter.FormatLongDate(item.ExpiresAt.Value);
        HasCertificateDetails = CertificateSubject.Length > 0 || CertificateThumbprint.Length > 0;

        if (DateOnly.TryParseExact(Read(item, VaultFieldNames.Created), IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly created))
            CreatedDate = new DateTimeOffset(created.ToDateTime(TimeOnly.MinValue));

        if (item.ExpiresAt != null)
            ExpiresDate = item.ExpiresAt.Value.ToLocalTime().Date;

        HashSet<string> known = KnownNames();

        foreach (VaultField field in item.Fields.Where(field => !known.Contains(field.Name) && field.Kind != VaultFieldKind.BackupCode))
            CustomFields.Add(new VaultCustomFieldViewModel(RemoveCustomField) { Name = field.Name, Value = field.Value.Reveal(), IsSecret = field.Kind == VaultFieldKind.Secret });

        foreach (VaultAttachment attachment in item.Attachments)
            Attachments.Add(new VaultEditorAttachmentViewModel(attachment, false, formatter.FormatItemSize(attachment.Length), RemoveAttachment));

        if ((item.Type is VaultItemType.Certificate or VaultItemType.File) && item.Attachments.Count > 0)
        {
            HasSource = true;
            SourceName = item.Attachments[0].FileName;
            SourceDetail = formatter.FormatItemSize(item.Attachments[0].Length);
        }
    }

    private string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Title))
            return formatter.GetString(StringKeys.VaultEditorNeedsTitle);

        if (IsEncrypting)
            return formatter.GetString(StringKeys.VaultEditorStillEncrypting);

        string? missing = Type switch
        {
            VaultItemType.Password when Password.Length == 0 && !HasBackupCodes => StringKeys.VaultEditorNeedsPassword,
            VaultItemType.AccessToken when Token.Trim().Length == 0 => StringKeys.VaultEditorNeedsToken,
            VaultItemType.Certificate when Attachments.Count == 0 && certificateBytes == null => StringKeys.VaultEditorNeedsFile,
            VaultItemType.File when Attachments.Count == 0 => StringKeys.VaultEditorNeedsFile,
            VaultItemType.SecureNote when Note.Trim().Length == 0 => StringKeys.VaultEditorNeedsNote,
            _ => null
        };

        if (missing != null)
            return formatter.GetString(missing);

        if (CustomFields.Any(custom => custom.Name.Trim().Length == 0 && custom.Value.Length > 0))
            return formatter.GetString(StringKeys.VaultEditorNeedsFieldName);

        if (CustomFields.Select(custom => custom.Name.Trim()).Where(name => name.Length > 0).Any(name => KnownNames().Contains(name)))
            return formatter.GetString(StringKeys.VaultEditorReservedFieldName);

        return null;
    }

    [RelayCommand]
    private void RegeneratePassword()
    {
        GeneratedPassword = SecretGenerator.Password((int)GeneratorLength, GeneratorUppercase, GeneratorLowercase, GeneratorDigits, GeneratorSymbols, GeneratorAvoidLookAlikes);
    }

    [RelayCommand]
    private void UseGeneratedPassword()
    {
        Password = GeneratedPassword;
    }

    [RelayCommand]
    private void RegenerateToken()
    {
        GeneratedToken = SecretGenerator.Token((int)TokenBytes, (TokenFormat)Math.Clamp(TokenFormatIndex, 0, 2), TokenPrefix.Trim());
    }

    [RelayCommand]
    private void UseGeneratedToken()
    {
        Token = GeneratedToken;
    }

    [RelayCommand]
    private void AddCustomField()
    {
        CustomFields.Add(new VaultCustomFieldViewModel(RemoveCustomField));
    }

    private void RemoveCustomField(VaultCustomFieldViewModel field)
    {
        CustomFields.Remove(field);
    }

    private void RemoveAttachment(VaultEditorAttachmentViewModel row)
    {
        Attachments.Remove(row);

        if (row.IsNew)
            store.Storage.DeleteAttachment(row.Attachment.Id);

        if ((IsFile || IsCertificate) && Attachments.Count == 0)
        {
            HasSource = false;
            SourceName = string.Empty;
            SourceDetail = string.Empty;
        }
    }

    /// <summary>
    /// Chooses the certificate, key file or file for this item, or another file to attach.
    /// </summary>
    [RelayCommand]
    private async Task ChooseFileAsync()
    {
        string? path = await files.PickFileAsync();

        if (path == null)
            return;

        if (IsCertificate)
        {
            await ReadCertificateAsync(path);
            return;
        }

        await EncryptAsync(path, IsFile);
    }

    [RelayCommand]
    private Task AttachFileAsync()
    {
        return AttachAsync();
    }

    private async Task AttachAsync()
    {
        string? path = await files.PickFileAsync();

        if (path != null)
            await EncryptAsync(path, false);
    }

    private async Task ReadCertificateAsync(string path)
    {
        ErrorText = string.Empty;

        try
        {
            byte[] bytes = await Task.Run(() =>
            {
                using Stream source = store.Storage.OpenOutsideFile(path);

                if (source.Length > CertificateReadLimit)
                    throw new InvalidDataException();

                using MemoryStream copy = new MemoryStream();
                source.CopyTo(copy);
                return copy.ToArray();
            });
            UseCertificateBytes(bytes, Path.GetFileName(path), Path.GetDirectoryName(path) ?? string.Empty);
        }
        catch (InvalidDataException)
        {
            ErrorText = formatter.GetString(StringKeys.VaultCertificateTooLarge);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = formatter.Format(StringKeys.VaultFileCouldNotRead, exception.Message);
        }
    }

    private void UseCertificateBytes(byte[] bytes, string fileName, string folder)
    {
        if (certificateBytes != null)
            CryptographicOperations.ZeroMemory(certificateBytes);

        foreach (VaultEditorAttachmentViewModel row in Attachments.Where(row => row.IsNew).ToList())
            RemoveAttachment(row);

        Attachments.Clear();
        certificateBytes = bytes;
        sourceFolder = folder;
        HasSource = true;
        SourceName = fileName;
        Inspect();
    }

    private void Inspect()
    {
        if (certificateBytes == null)
            return;

        CertificateDetails details = CertificateInspector.Inspect(certificateBytes, SourceName, FilePassword.Length == 0 ? null : FilePassword);
        NeedsFilePassword = details.NeedsPassword || SourceName.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase) || SourceName.EndsWith(".p12", StringComparison.OrdinalIgnoreCase);
        string kind = formatter.GetString(details.Kind switch
        {
            CertificateFileKind.Certificate => StringKeys.VaultCertificateKindCertificate,
            CertificateFileKind.PrivateKey => StringKeys.VaultCertificateKindKey,
            _ => StringKeys.VaultCertificateKindUnknown
        });
        string size = formatter.FormatItemSize(certificateBytes.Length);
        SourceDetail = sourceFolder.Length == 0 ? kind + " · " + size : kind + " · " + size + " · " + sourceFolder;
        HasCertificateDetails = details.Kind == CertificateFileKind.Certificate;
        CertificateSubject = details.Subject;
        CertificateIssuer = details.Issuer;
        CertificateThumbprint = details.Thumbprint;
        CertificateExpires = details.NotAfter == null ? string.Empty : formatter.FormatLongDate(details.NotAfter.Value);
        expiresFromCertificate = details.NotAfter;
        validFromCertificate = details.NotBefore;

        if (string.IsNullOrWhiteSpace(Title) && details.Subject.Length > 0)
            Title = CommonName(details.Subject);
    }

    private async Task EncryptAsync(string path, bool isMainFile)
    {
        ErrorText = string.Empty;
        encrypting?.Cancel();
        encrypting?.Dispose();
        encrypting = new CancellationTokenSource();
        CancellationToken cancellationToken = encrypting.Token;
        string fileName = Path.GetFileName(path);
        DateTimeOffset started = timeProvider.GetUtcNow();
        IsEncrypting = true;
        EncryptProgress = 0;
        EncryptTitle = formatter.Format(StringKeys.VaultEncryptingFile, fileName);
        EncryptPercentText = string.Empty;
        EncryptDetail = string.Empty;

        if (isMainFile)
        {
            foreach (VaultEditorAttachmentViewModel row in Attachments.ToList())
                RemoveAttachment(row);

            HasSource = true;
            SourceName = fileName;
            SourceDetail = Path.GetDirectoryName(path) ?? string.Empty;
        }

        try
        {
            VaultAttachment attachment = await Task.Run(async () =>
            {
                using Stream source = store.Storage.OpenOutsideFile(path);
                long total = source.Length;
                progressShown = -1;
                using ProgressReadStream counted = new ProgressReadStream(source, read => ShowProgress(read, total, started));
                return await store.AddAttachmentAsync(counted, fileName, cancellationToken);
            }, cancellationToken);
            Attachments.Add(new VaultEditorAttachmentViewModel(attachment, true, formatter.FormatItemSize(attachment.Length), RemoveAttachment));

            if (isMainFile)
            {
                SourceDetail = formatter.FormatItemSize(attachment.Length) + " · " + (Path.GetDirectoryName(path) ?? string.Empty);

                if (string.IsNullOrWhiteSpace(Title))
                    Title = Path.GetFileNameWithoutExtension(fileName);
            }
        }
        catch (OperationCanceledException)
        {
            if (isMainFile)
                HasSource = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            if (isMainFile)
                HasSource = false;

            ErrorText = formatter.Format(StringKeys.VaultFileCouldNotRead, exception.Message);
        }
        finally
        {
            IsEncrypting = false;
        }
    }

    private void ShowProgress(long read, long total, DateTimeOffset started)
    {
        long step = Math.Max(total / 200, 1);

        if (read != total && read - progressShown < step)
            return;

        progressShown = read;
        double fraction = total <= 0 ? 1 : (double)read / total;
        TimeSpan spent = timeProvider.GetUtcNow() - started;
        double secondsLeft = fraction <= 0 ? 0 : spent.TotalSeconds * (1 - fraction) / fraction;
        string percent = ((int)(fraction * 100)).ToString(CultureInfo.CurrentCulture) + "%";
        string detail = formatter.Format(StringKeys.VaultEncryptProgress, formatter.FormatCompactSize(read), formatter.FormatCompactSize(total), Math.Max(1, (int)Math.Round(secondsLeft)));
        Post(() =>
        {
            EncryptProgress = fraction * 100;
            EncryptPercentText = percent;
            EncryptDetail = detail;
        });
    }

    private void UpdateStrength()
    {
        if (Password.Length == 0)
        {
            StrengthLevel = 0;
            StrengthText = string.Empty;
            return;
        }

        PasswordStrength strength = PasswordStrengthMeter.Measure(Password);
        StrengthLevel = (int)strength;
        StrengthText = formatter.GetString(VaultViewModel.StrengthKey(strength));
    }
    #endregion

    #region Partial Methods
    /// <summary>
    /// A list box that loses its choice while its list is replaced reports -1; the item
    /// keeps its folder.
    /// </summary>
    partial void OnFolderIndexChanged(int oldValue, int newValue)
    {
        if (newValue < 0)
            FolderIndex = Math.Max(0, oldValue);
    }

    /// <summary>
    /// A choice sets the date; a date of one's own starts at the date already there.
    /// </summary>
    partial void OnExpiryIndexChanged(int oldValue, int newValue)
    {
        if (newValue < 0)
        {
            ExpiryIndex = oldValue;
            return;
        }

        if (!isSettingExpiry)
        {
            isSettingExpiry = true;
            DateTimeOffset today = new DateTimeOffset(timeProvider.GetLocalNow().Date);

            if (newValue == expiryNever)
                ExpiresDate = null;
            else if (newValue < expiryDays.Length)
                ExpiresDate = expiryDays[newValue] == DaysInYear ? today.AddYears(1) : today.AddDays(expiryDays[newValue]);
            else
                ExpiresDate ??= today.AddDays(expiryDays[1]);

            isSettingExpiry = false;
        }

        OnPropertyChanged(nameof(IsExpiryOnDate));
        UpdateExpiryHint();
    }

    partial void OnExpiresDateChanged(DateTimeOffset? value)
    {
        if (!isSettingExpiry)
        {
            isSettingExpiry = true;
            ExpiryIndex = value == null ? expiryNever : expiryOnDate;
            isSettingExpiry = false;
        }

        UpdateExpiryHint();
    }

    partial void OnPasswordChanged(string value)
    {
        UpdateStrength();
    }

    partial void OnFilePasswordChanged(string value)
    {
        if (IsCertificate && certificateBytes != null)
            Inspect();
    }

    partial void OnErrorTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasErrors));
    }

    partial void OnGeneratorLengthChanged(double value)
    {
        RegeneratePassword();
    }

    partial void OnGeneratorUppercaseChanged(bool value)
    {
        RegeneratePassword();
    }

    partial void OnGeneratorLowercaseChanged(bool value)
    {
        RegeneratePassword();
    }

    partial void OnGeneratorDigitsChanged(bool value)
    {
        RegeneratePassword();
    }

    partial void OnGeneratorSymbolsChanged(bool value)
    {
        RegeneratePassword();
    }

    partial void OnGeneratorAvoidLookAlikesChanged(bool value)
    {
        RegeneratePassword();
    }

    partial void OnTokenFormatIndexChanged(int value)
    {
        RegenerateToken();
    }

    partial void OnTokenBytesChanged(double value)
    {
        RegenerateToken();
    }

    partial void OnTokenPrefixChanged(string value)
    {
        RegenerateToken();
    }
    #endregion

    #region Static Methods
    private static string HeaderKey(VaultItemType type, bool isNew)
    {
        return (type, isNew) switch
        {
            (VaultItemType.Password, true) => StringKeys.VaultNewPassword,
            (VaultItemType.AccessToken, true) => StringKeys.VaultNewToken,
            (VaultItemType.Certificate, true) => StringKeys.VaultNewCertificate,
            (VaultItemType.SecureNote, true) => StringKeys.VaultNewNote,
            (VaultItemType.File, true) => StringKeys.VaultNewFile,
            (VaultItemType.Password, false) => StringKeys.VaultEditPassword,
            (VaultItemType.AccessToken, false) => StringKeys.VaultEditToken,
            (VaultItemType.Certificate, false) => StringKeys.VaultEditCertificate,
            (VaultItemType.SecureNote, false) => StringKeys.VaultEditNote,
            _ => StringKeys.VaultEditFile
        };
    }

    private static HashSet<string> KnownNames()
    {
        return new HashSet<string>(StringComparer.Ordinal) { VaultFieldNames.Username, VaultFieldNames.Password, VaultFieldNames.Website, VaultFieldNames.Service, VaultFieldNames.Token, VaultFieldNames.Scopes, VaultFieldNames.Created, VaultFieldNames.Expires, VaultFieldNames.Subject, VaultFieldNames.Issuer, VaultFieldNames.Thumbprint, VaultFieldNames.ValidFrom, VaultFieldNames.Passphrase, VaultFieldNames.Note };
    }

    private static List<string> SplitTags(string text)
    {
        return [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).Take(50)];
    }

    private static string Read(VaultItem item, string name)
    {
        VaultField? field = item.Field(name);
        return field == null ? string.Empty : field.Value.Reveal();
    }

    private static void SetText(VaultItem item, string name, string text, VaultFieldKind kind, DateTimeOffset now)
    {
        if (item.Field(name) == null && text.Length == 0)
            return;

        item.SetField(name, kind, SecretText.FromString(text), now);
    }

    private static string CommonName(string subject)
    {
        foreach (string part in subject.Split(','))
        {
            string trimmed = part.Trim();

            if (trimmed.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
                return trimmed[3..];
        }

        return subject;
    }
    #endregion
}
