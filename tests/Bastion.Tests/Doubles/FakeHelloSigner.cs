using System.Security.Cryptography;
using Bastion.Vault.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Signs like a Windows Hello key: deterministic for a key and challenge.
/// </summary>
public sealed class FakeHelloSigner : IHelloSigner
{
    #region Fields
    private byte[] key = RandomNumberGenerator.GetBytes(32);
    #endregion

    #region Properties
    public int Signatures { get; private set; }

    public bool Decline { get; set; }

    public List<string> Deleted { get; } = [];
    #endregion

    #region Public Methods
    public void ReplaceKey()
    {
        key = RandomNumberGenerator.GetBytes(32);
    }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(true);
    }

    public Task<byte[]?> SignAsync(string credentialName, byte[] challenge, CancellationToken cancellationToken)
    {
        if (Decline)
            return Task.FromResult<byte[]?>(null);

        Signatures++;
        return Task.FromResult<byte[]?>(HMACSHA256.HashData(key, challenge));
    }

    public Task DeleteAsync(string credentialName, CancellationToken cancellationToken)
    {
        Deleted.Add(credentialName);
        return Task.CompletedTask;
    }
    #endregion
}
