using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;

namespace Bastion.Vault.Services;

/// <summary>
/// Moves a found file into the vault: the file is encrypted as an attachment of a new
/// item, the item is saved, and only then is the original deleted, so a failure at any
/// step never loses the secret. A key or certificate file becomes a Certificate item with
/// what the file says about itself; a text file becomes a File item.
/// </summary>
public sealed class ExposedSecretMover
{
    #region Constants
    private const int InspectLimit = 1024 * 1024;
    public const string MovedTag = "moved";
    #endregion

    #region Fields
    private readonly VaultStore store;
    private readonly IScanFileSource source;
    private readonly TimeProvider timeProvider;
    #endregion

    public ExposedSecretMover(VaultStore store, IScanFileSource source, TimeProvider timeProvider)
    {
        this.store = store;
        this.source = source;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public async Task<MoveToVaultResult> MoveAsync(ExposedSecretFinding finding, CancellationToken cancellationToken)
    {
        string fileName = Path.GetFileName(finding.Path);
        VaultAttachment attachment;
        CertificateDetails? details = null;

        await using (Stream file = source.OpenFile(finding.Path, finding.Root))
        {
            if (finding.Kind == ExposedSecretKind.KeyOrCertificateFile && file.CanSeek && file.Length <= InspectLimit)
            {
                byte[] contents = new byte[file.Length];
                await file.ReadExactlyAsync(contents, cancellationToken);
                details = CertificateInspector.Inspect(contents, fileName, null);
                Array.Clear(contents);
                file.Position = 0;
            }

            attachment = await store.AddAttachmentAsync(file, fileName, cancellationToken);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        using VaultItem item = new VaultItem
        {
            Id = Guid.NewGuid(),
            Type = finding.Kind == ExposedSecretKind.KeyOrCertificateFile ? VaultItemType.Certificate : VaultItemType.File,
            Title = fileName
        };
        item.Tags.Add(MovedTag);
        item.Attachments.Add(attachment);
        item.Notes = SecretText.FromString($"Moved from {finding.Path}");

        if (details != null && details.Kind == CertificateFileKind.Certificate)
        {
            item.SetField(VaultFieldNames.Subject, VaultFieldKind.Text, SecretText.FromString(details.Subject), now);
            item.SetField(VaultFieldNames.Issuer, VaultFieldKind.Text, SecretText.FromString(details.Issuer), now);
            item.SetField(VaultFieldNames.Thumbprint, VaultFieldKind.Text, SecretText.FromString(details.Thumbprint), now);
            item.ExpiresAt = details.NotAfter;
        }

        VaultIndexEntry entry = store.Save(item);
        string? problem = source.Delete(finding.Path, finding.Root);
        return new MoveToVaultResult(entry, problem, finding.Kind != ExposedSecretKind.KeyOrCertificateFile);
    }
    #endregion
}
