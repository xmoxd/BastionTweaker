using System.Security.Cryptography;
using Bastion.Tests.Doubles;
using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Services;

namespace Bastion.Tests.Vault;

/// <summary>
/// Windows Hello as a real lock: the sealed copy opens only with the signature Windows
/// Hello makes, only after the master password was entered since Bastion started, and
/// only after "Lock now" or the idle lock. Windows Hello itself cannot run on a test
/// machine, so a signer stands in for it and signs the way a Hello key does: the same
/// signature for the same challenge.
/// </summary>
public sealed class VaultLockTests : IDisposable
{
    #region Fields
    private readonly VaultFixture vault = new VaultFixture();
    private readonly FakeHelloSigner signer = new FakeHelloSigner();
    private readonly VaultLock vaultLock;
    #endregion

    public VaultLockTests()
    {
        vaultLock = new VaultLock(vault.Store, signer) { HelloEnabled = true };
        vault.Create();
        vault.AddPassword("Mail", "alex", "fake-secret-mail");
    }

    #region Public Methods
    [Theory]
    [InlineData(VaultLockReason.LockNow)]
    [InlineData(VaultLockReason.Idle)]
    public async Task AfterLockNowOrTheIdleLockWindowsHelloOpensTheVaultAsync(VaultLockReason reason)
    {
        Assert.True(await vaultLock.PrepareHelloAsync(TestContext.Current.CancellationToken));

        vaultLock.Lock(reason);

        Assert.False(vault.Store.IsUnlocked);
        Assert.True(vaultLock.CanUnlockWithHello);
        Assert.Equal(VaultUnlockOutcome.Unlocked, (await vaultLock.UnlockWithHelloAsync(TestContext.Current.CancellationToken)).Outcome);
        Assert.Equal(["Mail"], vault.Store.Session!.Entries.Select(entry => entry.Title));
        Assert.Equal(2, signer.Signatures);
    }

    [Theory]
    [InlineData(VaultLockReason.WindowsLocked)]
    [InlineData(VaultLockReason.Sleep)]
    [InlineData(VaultLockReason.UserSwitched)]
    [InlineData(VaultLockReason.Exit)]
    [InlineData(VaultLockReason.Changed)]
    public async Task OtherLocksWipeEverythingAndNeedTheMasterPasswordAsync(VaultLockReason reason)
    {
        await vaultLock.PrepareHelloAsync(TestContext.Current.CancellationToken);

        vaultLock.Lock(reason);

        Assert.False(vaultLock.CanUnlockWithHello);
        Assert.Equal(VaultUnlockOutcome.Refused, (await vaultLock.UnlockWithHelloAsync(TestContext.Current.CancellationToken)).Outcome);
        Assert.False(vault.Store.IsUnlocked);
    }

    [Fact]
    public async Task WithWindowsHelloOffEveryLockWipesEverythingAsync()
    {
        vaultLock.HelloEnabled = false;

        Assert.False(await vaultLock.PrepareHelloAsync(TestContext.Current.CancellationToken));
        vaultLock.Lock(VaultLockReason.LockNow);

        Assert.False(vaultLock.CanUnlockWithHello);
        Assert.Equal(0, signer.Signatures);
    }

    [Fact]
    public async Task WindowsHelloCannotOpenAVaultTheMasterPasswordHasNotOpenedSinceStartAsync()
    {
        vault.Store.Lock();
        using VaultLock fresh = new VaultLock(vault.Reopen(), signer) { HelloEnabled = true };

        Assert.False(await fresh.PrepareHelloAsync(TestContext.Current.CancellationToken));
        Assert.False(fresh.CanUnlockWithHello);
        Assert.Equal(VaultUnlockOutcome.Refused, (await fresh.UnlockWithHelloAsync(TestContext.Current.CancellationToken)).Outcome);
    }

    [Fact]
    public async Task ADeclinedOrDifferentSignatureOpensNothingAsync()
    {
        await vaultLock.PrepareHelloAsync(TestContext.Current.CancellationToken);
        vaultLock.Lock(VaultLockReason.LockNow);

        signer.Decline = true;
        Assert.Equal(VaultUnlockOutcome.Refused, (await vaultLock.UnlockWithHelloAsync(TestContext.Current.CancellationToken)).Outcome);
        Assert.True(vaultLock.CanUnlockWithHello);

        signer.Decline = false;
        signer.ReplaceKey();
        Assert.Equal(VaultUnlockOutcome.WrongPassword, (await vaultLock.UnlockWithHelloAsync(TestContext.Current.CancellationToken)).Outcome);
        Assert.False(vault.Store.IsUnlocked);
        Assert.False(vaultLock.CanUnlockWithHello);
    }

    [Fact]
    public async Task TurningWindowsHelloOffRemovesItsCredentialAndTheSealedCopyAsync()
    {
        await vaultLock.PrepareHelloAsync(TestContext.Current.CancellationToken);
        Guid vaultId = vault.Store.Session!.VaultId;

        await vaultLock.TurnOffHelloAsync(TestContext.Current.CancellationToken);
        vaultLock.Lock(VaultLockReason.LockNow);

        Assert.Equal([VaultLock.CredentialName(vaultId)], signer.Deleted);
        Assert.False(vaultLock.CanUnlockWithHello);
    }

    public void Dispose()
    {
        vaultLock.Dispose();
        vault.Dispose();
    }
    #endregion
}
