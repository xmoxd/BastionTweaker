using System.Globalization;
using System.Text;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;

namespace Bastion.Vault.Services;

/// <summary>
/// One item as readable text, for the plain export the person asks for after a warning.
/// <paramref name="label"/> turns a stored field name into the label the app shows.
/// </summary>
public static class VaultPlainText
{
    #region Constants
    /// <summary>
    /// Asked of <c>label</c> for the word after a used backup code.
    /// </summary>
    public const string UsedLabel = "used";
    #endregion

    #region Static Methods
    public static string Format(VaultItem item, Func<string, string> label)
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine(item.Title);
        text.AppendLine(new string('=', Math.Max(item.Title.Length, 3)));

        foreach (VaultField field in item.Fields)
        {
            if (field.Kind != VaultFieldKind.BackupCode)
            {
                text.Append(label(field.Name)).Append(": ").AppendLine(field.Value.Reveal());
                continue;
            }

            text.Append(label(VaultFieldNames.BackupCodePrefix)).Append(": ").Append(field.Value.Reveal());

            if (field.UsedAt.HasValue)
                text.Append(" (").Append(label(UsedLabel)).Append(' ').Append(field.UsedAt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(')');

            text.AppendLine();
        }

        if (item.Tags.Count > 0)
            text.Append(label("tags")).Append(": ").AppendLine(string.Join(", ", item.Tags));

        if (item.ExpiresAt.HasValue)
            text.Append(label(VaultFieldNames.Expires)).Append(": ").AppendLine(item.ExpiresAt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        if (!item.Notes.IsEmpty)
        {
            text.AppendLine();
            text.AppendLine(item.Notes.Reveal());
        }

        foreach (VaultAttachment attachment in item.Attachments)
            text.Append(label("file")).Append(": ").AppendLine(attachment.FileName);

        return text.ToString();
    }
    #endregion
}
