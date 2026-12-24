using Bastion.Vault.Interfaces;

namespace Bastion.App.SampleData;

/// <summary>
/// Windows Hello in sample data mode: never available, so the sample vault never touches
/// the PC's Hello keys.
/// </summary>
public sealed class SampleHelloSigner : IHelloSigner
{
    #region Public Methods
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(false);
    }

    public Task<byte[]?> SignAsync(string credentialName, byte[] challenge, CancellationToken cancellationToken)
    {
        return Task.FromResult<byte[]?>(null);
    }

    public Task DeleteAsync(string credentialName, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
    #endregion
}
