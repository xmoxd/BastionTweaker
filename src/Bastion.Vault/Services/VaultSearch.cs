using Bastion.Vault.Enums;
using Bastion.Vault.Model;

namespace Bastion.Vault.Services;

/// <summary>
/// Search and filters over the index only, so nothing is decrypted to search. Words in
/// the query must each appear in the title, the second line or a tag, ignoring case.
/// Favourites come first, then titles in order.
/// </summary>
public static class VaultSearch
{
    #region Static Methods
    public static List<VaultIndexEntry> Find(IReadOnlyList<VaultIndexEntry> entries, string query, VaultItemType? type, string? tag, bool favouritesOnly)
    {
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        List<VaultIndexEntry> found = [];

        foreach (VaultIndexEntry entry in entries)
        {
            if (type.HasValue && entry.Type != type.Value)
                continue;

            if (favouritesOnly && !entry.Favourite)
                continue;

            if (tag != null && !entry.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
                continue;

            if (words.All(word => Matches(entry, word)))
                found.Add(entry);
        }

        found.Sort(Compare);
        return found;
    }

    public static List<string> Tags(IReadOnlyList<VaultIndexEntry> entries)
    {
        return [.. entries.SelectMany(entry => entry.Tags).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    private static bool Matches(VaultIndexEntry entry, string word)
    {
        if (entry.Title.Contains(word, StringComparison.OrdinalIgnoreCase) || entry.Subtitle.Contains(word, StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (string tag in entry.Tags)
        {
            if (tag.Contains(word, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static int Compare(VaultIndexEntry first, VaultIndexEntry second)
    {
        if (first.Favourite != second.Favourite)
            return first.Favourite ? -1 : 1;

        int byTitle = StringComparer.CurrentCultureIgnoreCase.Compare(first.Title, second.Title);
        return byTitle != 0 ? byTitle : first.Id.CompareTo(second.Id);
    }
    #endregion
}
