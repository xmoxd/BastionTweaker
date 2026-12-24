namespace Bastion.Vault.Interfaces;

/// <summary>
/// A Windows Hello key credential for this vault. Signing asks the person to confirm with
/// Windows Hello; the signature comes from a key Windows keeps for them (in the TPM where
/// there is one) and is the same each time for the same challenge.
/// </summary>
public interface IHelloSigner
{
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The signature, or null when the person declined, Windows Hello failed or is not
    /// set up. Creates the credential the first time.
    /// </summary>
    public Task<byte[]?> SignAsync(string credentialName, byte[] challenge, CancellationToken cancellationToken);

    public Task DeleteAsync(string credentialName, CancellationToken cancellationToken);
}
