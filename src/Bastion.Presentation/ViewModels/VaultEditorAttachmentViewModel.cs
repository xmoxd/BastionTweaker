using Bastion.Vault.Model;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// An attached file in the add and edit form, already encrypted into the vault's
/// attachments folder, with "Remove".
/// </summary>
public sealed partial class VaultEditorAttachmentViewModel
{
    #region Fields
    private readonly Action<VaultEditorAttachmentViewModel> remove;
    #endregion

    #region Properties
    public VaultAttachment Attachment { get; }

    public bool IsNew { get; }

    public string FileName
    {
        get
        {
            return Attachment.FileName;
        }
    }

    public string DetailText { get; }
    #endregion

    public VaultEditorAttachmentViewModel(VaultAttachment attachment, bool isNew, string detailText, Action<VaultEditorAttachmentViewModel> remove)
    {
        Attachment = attachment;
        IsNew = isNew;
        DetailText = detailText;
        this.remove = remove;
    }

    #region Private Methods
    [RelayCommand]
    private void Remove()
    {
        remove(this);
    }
    #endregion
}
