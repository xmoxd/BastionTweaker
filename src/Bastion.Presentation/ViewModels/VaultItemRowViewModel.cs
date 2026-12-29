using Bastion.Presentation.Enums;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One row in the vault list, built from the index alone: icon, title, type and subtitle,
/// favourite star and expiry badge. Opening a row decrypts that item only.
/// </summary>
public sealed class VaultItemRowViewModel
{
    #region Properties
    public VaultIndexEntry Entry { get; }

    public Guid Id
    {
        get
        {
            return Entry.Id;
        }
    }

    public string Glyph { get; }

    public string Title
    {
        get
        {
            return Entry.Title;
        }
    }

    public string SubtitleText { get; }

    public bool IsFavourite
    {
        get
        {
            return Entry.Favourite;
        }
    }

    public ExpiryBadge Badge { get; }

    public string BadgeText { get; }

    public bool HasBadge
    {
        get
        {
            return Badge != ExpiryBadge.None;
        }
    }

    public string Folder
    {
        get
        {
            return Entry.Folder;
        }
    }

    /// <summary>
    /// How far the row is indented: one level further than the folder it is in.
    /// </summary>
    public int Level
    {
        get
        {
            return VaultFolders.Depth(Entry.Folder);
        }
    }
    #endregion

    public VaultItemRowViewModel(VaultIndexEntry entry, string typeText, ExpiryBadge badge, string badgeText)
    {
        Entry = entry;
        Glyph = GlyphOf(entry.Type);
        if (string.IsNullOrWhiteSpace(entry.Subtitle))
        {
            SubtitleText = typeText;
        }
        else
        {
            SubtitleText = entry.Type == VaultItemType.Password ? entry.Subtitle : typeText + " · " + entry.Subtitle;
        }
        Badge = badge;
        BadgeText = badgeText;
    }

    #region Override Methods
    /// <summary>
    /// The list reads the row's name from here, for screen readers and UI automation.
    /// </summary>
    public override string ToString()
    {
        return Title;
    }
    #endregion

    #region Static Methods
    public static string GlyphOf(VaultItemType type)
    {
        return type switch
        {
            VaultItemType.Password => "\uE8D7",
            VaultItemType.AccessToken => "\uE943",
            VaultItemType.Certificate => "\uEB95",
            VaultItemType.SecureNote => "\uE70B",
            _ => "\uE8A5"
        };
    }
    #endregion
}
