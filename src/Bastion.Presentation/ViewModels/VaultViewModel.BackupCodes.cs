using Bastion.Core.Enums;
using Bastion.Presentation.Constants;
using Bastion.Vault.Format;
using Bastion.Vault.Model;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Backup codes in the open item: copying one, ticking it as used, which saves the item at
/// once, and deleting the text file the codes were read from when the person asked for it.
/// </summary>
public sealed partial class VaultViewModel
{
    #region Fields
    /// <summary>
    /// Ticks saved one at a time, in the order they were made.
    /// </summary>
    private readonly SemaphoreSlim codeSaves = new SemaphoreSlim(1, 1);
    #endregion

    #region Private Methods
    private void CopyCode(VaultField field)
    {
        CopySecret(field.Value.Reveal(), Detail?.Title ?? string.Empty);
    }

    private async Task MarkCodeUsedAsync(VaultField field, bool used)
    {
        VaultItemDetailViewModel? detail = Detail;

        if (detail == null || !store.IsUnlocked)
            return;

        field.UsedAt = used ? timeProvider.GetUtcNow() : null;
        await codeSaves.WaitAsync();

        try
        {
            if (!ReferenceEquals(Detail, detail) || !store.IsUnlocked)
                return;

            await Task.Run(() => store.Save(detail.Item));
            Record(PersonalAction.Changed, detail.Title);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException or IOException or UnauthorizedAccessException or VaultFormatException)
        {
            ShowNoticeText(formatter.GetString(StringKeys.VaultCouldNotSaveTitle), formatter.Format(StringKeys.VaultCouldNotSave, exception.Message));
        }
        finally
        {
            codeSaves.Release();
        }

        Refresh();
    }

    /// <summary>
    /// Deletes the text file the codes came from, once they are saved in the vault.
    /// </summary>
    private async Task DeleteCodesFileAsync(string? path)
    {
        if (path == null)
            return;

        try
        {
            await Task.Run(() => store.Storage.DeleteOutsideFile(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowNoticeText(formatter.GetString(StringKeys.VaultCodesFileNotDeletedTitle), formatter.Format(StringKeys.VaultCodesFileNotDeleted, Path.GetFileName(path), exception.Message));
        }
    }
    #endregion
}
