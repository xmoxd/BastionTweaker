using System.Globalization;
using System.Text;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The selected item on the right of the vault list: every secret masked with Show and
/// Copy, the item's facts, tags, notes, attached files and earlier values. It owns the
/// decrypted item and wipes it when disposed, which happens when another item is opened
/// or the vault locks.
/// </summary>
public sealed class VaultItemDetailViewModel : IDisposable
{
    #region Static Fields
    private static readonly HashSet<string> secretNames = new HashSet<string>(StringComparer.Ordinal) { VaultFieldNames.Password, VaultFieldNames.Token, VaultFieldNames.Passphrase, VaultFieldNames.Note };
    #endregion

    #region Fields
    private readonly DisplayFormatter formatter;
    private readonly Action<VaultFieldViewModel> copy;
    #endregion

    #region Properties
    public VaultItem Item { get; }

    public VaultIndexEntry Entry { get; }

    public string Glyph { get; }

    public string Title { get; }

    public string TypeLine { get; }

    public ExpiryBadge Badge { get; }

    public string BadgeText { get; }

    /// <summary>
    /// The pill beside the type in the item's header: an expired item says when it expired.
    /// </summary>
    public string HeaderBadgeText { get; }

    /// <summary>
    /// A certificate or key file says its details were read from the file and nothing was
    /// added to the Windows certificate store.
    /// </summary>
    public bool IsCertificate { get; }

    public bool HasBadge
    {
        get
        {
            return Badge != ExpiryBadge.None;
        }
    }

    public bool IsFavourite { get; }

    public List<VaultFieldViewModel> Fields { get; } = [];

    public List<VaultFieldViewModel> Facts { get; } = [];

    /// <summary>
    /// The facts two to a row, as the item view shows them.
    /// </summary>
    public List<VaultFactRowViewModel> FactRows { get; }

    /// <summary>
    /// Full-width fields shown below the facts, as a certificate's thumbprint and its file's
    /// password are in Figma.
    /// </summary>
    public List<VaultFieldViewModel> LowerFields { get; } = [];

    public string NotesText { get; }

    public bool HasNotes
    {
        get
        {
            return NotesText.Length > 0;
        }
    }

    public List<VaultAttachmentViewModel> Attachments { get; } = [];

    public bool HasAttachments
    {
        get
        {
            return Attachments.Count > 0;
        }
    }

    public string EarlierTitle { get; }

    public List<VaultEarlierValueViewModel> Earlier { get; } = [];

    public bool HasEarlier
    {
        get
        {
            return Earlier.Count > 0;
        }
    }

    /// <summary>
    /// The site's two-factor backup codes, or null when the item has none.
    /// </summary>
    public VaultBackupCodesViewModel? BackupCodes { get; }

    public bool HasBackupCodes
    {
        get
        {
            return BackupCodes != null;
        }
    }

    /// <summary>
    /// Backup codes belong to an account, so only an open password offers to add them.
    /// </summary>
    public bool CanHaveBackupCodes
    {
        get
        {
            return Item.Type == VaultItemType.Password;
        }
    }

    public string CodesButtonText
    {
        get
        {
            return formatter.GetString(HasBackupCodes ? StringKeys.VaultReplaceBackupCodes : StringKeys.VaultAddBackupCodes);
        }
    }
    #endregion

    public VaultItemDetailViewModel(VaultItem item, VaultIndexEntry entry, string typeText, string badgeText, DisplayFormatter formatter, DateTimeOffset now, Action<VaultFieldViewModel> copy, Func<VaultAttachment, Task> saveAttachment, Action<VaultField> copyCode, Func<VaultField, bool, Task> markCodeUsed)
    {
        Item = item;
        Entry = entry;
        this.formatter = formatter;
        this.copy = copy;
        Glyph = VaultItemRowViewModel.GlyphOf(item.Type);
        Title = item.Title;
        Badge = ExpiryRules.Badge(item.ExpiresAt, now);

        // An item with an expiry pill leaves the change date out, so the pill has room. An
        // item in a folder says which one. Figma: Vault - Folders in the list.
        string folder = VaultFolders.Name(entry.Folder);

        if (folder.Length == 0)
        {
            TypeLine = Badge == ExpiryBadge.None ? formatter.Format(StringKeys.VaultTypeLine, typeText, formatter.FormatLongDate(entry.UpdatedAt)) : typeText;
        }
        else
        {
            TypeLine = Badge == ExpiryBadge.None ? formatter.Format(StringKeys.VaultTypeLineInFolder, typeText, folder, formatter.FormatLongDate(entry.UpdatedAt)) : formatter.Format(StringKeys.VaultTypeInFolder, typeText, folder);
        }

        BadgeText = badgeText;
        HeaderBadgeText = Badge == ExpiryBadge.Expired && item.ExpiresAt != null ? formatter.Format(StringKeys.VaultBadgeExpiredOn, formatter.FormatLongDate(item.ExpiresAt.Value)) : badgeText;
        IsCertificate = item.Type == VaultItemType.Certificate;
        IsFavourite = item.Favourite;
        AddFields(item, now);
        FactRows = VaultFactRowViewModel.Pair(Facts);
        List<VaultField> codes = VaultBackupCodes.Codes(item);

        if (codes.Count > 0)
            BackupCodes = new VaultBackupCodesViewModel(codes, item.Title, formatter, copyCode, markCodeUsed);
        NotesText = item.Type == VaultItemType.SecureNote ? string.Empty : Encoding.UTF8.GetString(item.Notes.Bytes);
        string saveText = formatter.GetString(item.Type == VaultItemType.Certificate ? StringKeys.VaultExport : StringKeys.VaultSaveCopy);

        foreach (VaultAttachment attachment in item.Attachments)
            Attachments.Add(new VaultAttachmentViewModel(attachment, formatter.Format(StringKeys.VaultAttachmentLine, attachment.FileName, formatter.FormatItemSize(attachment.Length)), saveText, saveAttachment));

        EarlierTitle = formatter.GetString(item.Type switch
        {
            VaultItemType.Password => StringKeys.VaultEarlierPasswords,
            VaultItemType.AccessToken => StringKeys.VaultEarlierTokens,
            _ => StringKeys.VaultEarlierValues
        });

        foreach (VaultHistoryEntry earlier in item.History.Where(earlier => IsSecretName(item, earlier.FieldName)))
        {
            string whenKey = string.Equals(earlier.FieldName, VaultFieldNames.BackupCodes, StringComparison.Ordinal) ? StringKeys.VaultCodesReplacedOn : StringKeys.VaultReplacedOn;
            Earlier.Add(new VaultEarlierValueViewModel(earlier.Value, formatter.Format(whenKey, formatter.FormatLongDate(earlier.ChangedAt))));
        }
    }

    #region Public Methods
    public void EndAllReveals()
    {
        foreach (VaultFieldViewModel field in Fields.Concat(Facts).Concat(LowerFields))
            field.EndReveal();

        foreach (VaultEarlierValueViewModel earlier in Earlier)
            earlier.EndReveal();

        BackupCodes?.EndReveal();
    }

    public void Dispose()
    {
        EndAllReveals();
        Item.Dispose();
    }
    #endregion

    #region Private Methods
    private void AddFields(VaultItem item, DateTimeOffset now)
    {
        switch (item.Type)
        {
            case VaultItemType.Password:
                AddWide(item, VaultFieldNames.Username, StringKeys.VaultFieldUsername);
                AddWide(item, VaultFieldNames.Password, StringKeys.VaultFieldPassword);
                AddFact(item, VaultFieldNames.Website, StringKeys.VaultFieldWebsite);
                AddTags(item);
                break;
            case VaultItemType.AccessToken:
                AddWide(item, VaultFieldNames.Token, StringKeys.VaultFieldToken);
                AddFact(item, VaultFieldNames.Service, StringKeys.VaultFieldService);
                AddChips(StringKeys.VaultFieldScopes, Text(item, VaultFieldNames.Scopes).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                AddDate(Text(item, VaultFieldNames.Created), StringKeys.VaultFieldCreated);
                AddExpiry(item);
                AddTags(item);
                AddReminders(item, now);
                break;
            case VaultItemType.Certificate:
                AddFact(item, VaultFieldNames.Subject, StringKeys.VaultFieldSubject);
                AddFact(item, VaultFieldNames.Issuer, StringKeys.VaultFieldIssuer);
                AddDate(Text(item, VaultFieldNames.ValidFrom), StringKeys.VaultFieldValidFrom);
                AddExpiry(item);
                AddWide(item, VaultFieldNames.Thumbprint, StringKeys.VaultFieldThumbprint, true);
                AddWide(item, VaultFieldNames.Passphrase, StringKeys.VaultFieldPassphrase, true);
                AddTags(item);
                AddReminders(item, now);
                break;
            case VaultItemType.SecureNote:
                AddWide(item, VaultFieldNames.Note, StringKeys.VaultFieldNote);
                AddTags(item);
                Facts.Add(new VaultFieldViewModel(formatter.GetString(StringKeys.VaultFieldCreated), SecretText.FromString(formatter.FormatLongDate(item.CreatedAt)), false, false, false, false, [], copy));
                break;
            default:
                AddTags(item);
                break;
        }

        HashSet<string> known = new HashSet<string>(StringComparer.Ordinal) { VaultFieldNames.Username, VaultFieldNames.Password, VaultFieldNames.Website, VaultFieldNames.Token, VaultFieldNames.Service, VaultFieldNames.Scopes, VaultFieldNames.Created, VaultFieldNames.Expires, VaultFieldNames.Subject, VaultFieldNames.Issuer, VaultFieldNames.Thumbprint, VaultFieldNames.ValidFrom, VaultFieldNames.Passphrase, VaultFieldNames.Note };

        foreach (VaultField custom in item.Fields.Where(field => !known.Contains(field.Name) && field.Kind != VaultFieldKind.BackupCode && !field.Value.IsEmpty))
        {
            bool secret = custom.Kind == VaultFieldKind.Secret;
            Facts.Add(new VaultFieldViewModel(custom.Name, custom.Value, secret, custom.Kind == VaultFieldKind.Multiline, true, secret, [], copy));
        }
    }

    private void AddWide(VaultItem item, string name, string labelKey, bool belowFacts = false)
    {
        VaultField? field = item.Field(name);

        if (field == null || field.Value.IsEmpty)
            return;

        bool secret = field.Kind == VaultFieldKind.Secret || secretNames.Contains(name);
        (belowFacts ? LowerFields : Fields).Add(new VaultFieldViewModel(formatter.GetString(labelKey), field.Value, secret, field.Kind == VaultFieldKind.Multiline, true, true, [], copy));
    }

    private void AddFact(VaultItem item, string name, string labelKey, bool canCopy = false)
    {
        VaultField? field = item.Field(name);

        if (field == null || field.Value.IsEmpty)
            return;

        Facts.Add(new VaultFieldViewModel(formatter.GetString(labelKey), field.Value, false, false, canCopy, false, [], copy));
    }

    private void AddChips(string labelKey, IReadOnlyList<string> chips)
    {
        if (chips.Count == 0)
            return;

        Facts.Add(new VaultFieldViewModel(formatter.GetString(labelKey), SecretText.Empty(), false, false, false, false, chips, copy));
    }

    private void AddTags(VaultItem item)
    {
        AddChips(StringKeys.VaultFieldTags, item.Tags);
    }

    private void AddDate(string isoDate, string labelKey)
    {
        if (!DateOnly.TryParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            return;

        Facts.Add(new VaultFieldViewModel(formatter.GetString(labelKey), SecretText.FromString(formatter.FormatLongDate(date)), false, false, false, false, [], copy));
    }

    private void AddExpiry(VaultItem item)
    {
        if (item.ExpiresAt == null)
        {
            if (item.Type == VaultItemType.AccessToken)
                Facts.Add(new VaultFieldViewModel(formatter.GetString(StringKeys.VaultFieldExpires), SecretText.FromString(formatter.GetString(StringKeys.VaultExpiryNever)), false, false, false, false, [], copy));

            return;
        }

        Facts.Add(new VaultFieldViewModel(formatter.GetString(StringKeys.VaultFieldExpires), SecretText.FromString(formatter.FormatLongDate(item.ExpiresAt.Value)), false, false, false, false, [], copy));
    }

    private void AddReminders(VaultItem item, DateTimeOffset now)
    {
        // Once an item has expired its reminders are behind it.
        if (item.ExpiresAt == null || item.ExpiresAt.Value < now)
            return;

        Facts.Add(new VaultFieldViewModel(formatter.GetString(StringKeys.VaultFieldReminders), SecretText.FromString(formatter.GetString(StringKeys.VaultRemindersText)), false, false, false, false, [], copy));
    }
    #endregion

    #region Static Methods
    private static string Text(VaultItem item, string name)
    {
        VaultField? field = item.Field(name);
        return field == null ? string.Empty : Encoding.UTF8.GetString(field.Value.Bytes);
    }

    private static bool IsSecretName(VaultItem item, string name)
    {
        if (secretNames.Contains(name) || string.Equals(name, VaultFieldNames.BackupCodes, StringComparison.Ordinal))
            return true;

        VaultField? field = item.Field(name);
        return field?.Kind == VaultFieldKind.Secret || (item.Type == VaultItemType.SecureNote && string.Equals(name, VaultFieldNames.Note, StringComparison.Ordinal));
    }
    #endregion
}
