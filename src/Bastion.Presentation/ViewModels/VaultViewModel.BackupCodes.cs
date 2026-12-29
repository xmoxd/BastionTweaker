using Bastion.Core.Enums;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Backup codes in the open item: copying one, ticking it as used, which saves the item at
/// once, and deleting the text file the codes were read from when the person asked for it.
/// Codes can also be added without the password form: "Backup codes" in Add item asks for
/// the account's name and the codes, and "Add backup codes" in an open password adds them
/// to it. Either saves as soon as the dialog closes. Figma: Vault - Backup codes on their own.
/// </summary>
public sealed partial class VaultViewModel
{
    #region Fields
    /// <summary>
    /// Ticks saved one at a time, in the order they were made.
    /// </summary>
    private readonly SemaphoreSlim codeSaves = new SemaphoreSlim(1, 1);
    #endregion

    #region Public Methods
    /// <summary>
    /// Readies the codes dialog for the open password. False when no password is open.
    /// </summary>
    public bool StartBackupCodes()
    {
        if (Detail == null || Detail.Item.Type != VaultItemType.Password || !store.IsUnlocked)
            return false;

        VaultItem item = Detail.Item;
        CloseEditor(true);
        Editor = new VaultEditorViewModel(item.Type, item, store, files, formatter, timeProvider) { IsCodesOnly = true };
        Editor.PrepareBackupCodes();
        return true;
    }

    /// <summary>
    /// Readies the codes dialog for a new account kept only for its codes.
    /// </summary>
    public bool StartNewBackupCodes()
    {
        if (!store.IsUnlocked)
            return false;

        CloseEditor(true);
        Editor = new VaultEditorViewModel(VaultItemType.Password, null, store, files, formatter, timeProvider) { IsCodesOnly = true };
        Editor.PrepareBackupCodes();
        return true;
    }

    /// <summary>
    /// Saves the item once the codes dialog closes with Save codes, or drops the dialog's
    /// work when it was cancelled. Does nothing for the dialog opened from the form.
    /// </summary>
    public async Task FinishBackupCodesAsync(bool saved)
    {
        VaultEditorViewModel? editor = Editor;

        if (editor == null || !editor.IsCodesOnly)
            return;

        if (!saved)
        {
            CloseEditor(true);
            return;
        }

        await SaveEditorCommand.ExecuteAsync(null);

        // A problem the dialog could not show, such as a name already rejected, is shown in the form.
        if (ReferenceEquals(Editor, editor))
            Panel = VaultPanel.Editor;
    }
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
