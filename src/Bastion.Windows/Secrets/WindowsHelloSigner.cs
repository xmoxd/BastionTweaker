using Bastion.Vault.Interfaces;
using Windows.Security.Credentials;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace Bastion.Windows.Secrets;

/// <summary>
/// A Windows Hello key credential, created for the vault the first time it is used.
/// Windows keeps the private key for the signed-in person (in the TPM where there is
/// one) and uses it only after they confirm with their face, fingerprint or PIN. The
/// signature over the same challenge is the same each time, which is what lets it stand
/// in for the master password after "Lock now".
/// </summary>
public sealed class WindowsHelloSigner : IHelloSigner
{
    #region Public Methods
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await KeyCredentialManager.IsSupportedAsync().AsTask(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    public async Task<byte[]?> SignAsync(string credentialName, byte[] challenge, CancellationToken cancellationToken)
    {
        try
        {
            KeyCredentialRetrievalResult opened = await KeyCredentialManager.OpenAsync(credentialName).AsTask(cancellationToken);

            if (opened.Status == KeyCredentialStatus.NotFound)
                opened = await KeyCredentialManager.RequestCreateAsync(credentialName, KeyCredentialCreationOption.FailIfExists).AsTask(cancellationToken);

            if (opened.Status != KeyCredentialStatus.Success)
                return null;

            IBuffer data = CryptographicBuffer.CreateFromByteArray(challenge);
            KeyCredentialOperationResult signed = await opened.Credential.RequestSignAsync(data).AsTask(cancellationToken);

            if (signed.Status != KeyCredentialStatus.Success || signed.Result == null)
                return null;

            CryptographicBuffer.CopyToByteArray(signed.Result, out byte[] signature);
            return signature;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string credentialName, CancellationToken cancellationToken)
    {
        try
        {
            await KeyCredentialManager.DeleteAsync(credentialName).AsTask(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Already gone.
        }
    }
    #endregion
}
