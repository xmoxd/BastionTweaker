using Bastion.Vault.Model;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// An attached file in the item view, with "Save a copy" (or "Export" for a certificate).
/// </summary>
public sealed partial class VaultAttachmentViewModel
{
    #region Fields
    private readonly Func<VaultAttachment, Task> save;
    #endregion

    #region Properties
    public VaultAttachment Attachment { get; }

    public string FileName
    {
        get
        {
            return Attachment.FileName;
        }
    }

    public string DetailText { get; }

    public string SaveText { get; }
    #endregion

    public VaultAttachmentViewModel(VaultAttachment attachment, string detailText, string saveText, Func<VaultAttachment, Task> save)
    {
        Attachment = attachment;
        DetailText = detailText;
        SaveText = saveText;
        this.save = save;
    }

    #region Private Methods
    [RelayCommand]
    private Task SaveAsync()
    {
        return save(Attachment);
    }
    #endregion
}
