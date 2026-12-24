using System.Buffers.Binary;
using System.Diagnostics;
using Bastion.Tests.Fixtures;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Tests.Vault;

/// <summary>
/// The vault file: wrong passwords, tampering, truncation, unknown versions, header limits,
/// swapped and rolled-back items, and the recovery key.
/// </summary>
[Collection(TimingGroup.Name)]
public sealed class VaultFormatTests : IDisposable
{
    #region Constants
    private const int MemoryOffset = 4 + 2 + 4;
    #endregion

    #region Fields
    private readonly VaultFixture vault = new VaultFixture();
    #endregion

    #region Public Methods
    [Fact]
    public void ANewVaultOpensWithItsPasswordAndHoldsNoPlainText()
    {
        vault.Create();
        vault.AddPassword("Contoso mail", "alex@contoso.example", "Tr0ub4dor&3-not-real");
        vault.Store.Lock();

        using VaultStore reopened = vault.Reopen();
        VaultUnlockResult result = reopened.Unlock(VaultFixture.Password);

        Assert.Equal(VaultUnlockOutcome.Unlocked, result.Outcome);
        VaultIndexEntry entry = Assert.Single(reopened.Session!.Entries);
        using VaultItem item = reopened.Open(entry.Id);
        Assert.Equal("Tr0ub4dor&3-not-real", item.Field(VaultFieldNames.Password)!.Value.Reveal());
        Assert.False(Contains(vault.Storage.Vault!, "Tr0ub4dor"));
        Assert.False(Contains(vault.Storage.Vault!, "Contoso"));
        Assert.False(Contains(vault.Storage.Vault!, "alex@"));
    }

    [Fact]
    public void AMasterPasswordShorterThanTwelveCharactersIsRefused()
    {
        Assert.Throws<ArgumentException>(() => vault.Store.Create("elevenchars"));
        Assert.Equal(PasswordStrength.TooShort, PasswordStrengthMeter.Measure("elevenchars"));
        Assert.Equal(PasswordStrength.Weak, PasswordStrengthMeter.Measure("password1234"));
        Assert.True(PasswordStrengthMeter.Measure("vT9#qL2!mZ7$wR4&") >= PasswordStrength.Good);
    }

    [Fact]
    public void AWrongPasswordIsRefusedAndEachNextTryWaitsLonger()
    {
        vault.Create();
        vault.Store.Lock();

        VaultUnlockResult first = vault.Store.Unlock("not the password at all");
        VaultUnlockResult tooSoon = vault.Store.Unlock(VaultFixture.Password);
        vault.Time.Advance(first.Wait);
        VaultUnlockResult second = vault.Store.Unlock("still not the password");

        Assert.Equal(VaultUnlockOutcome.WrongPassword, first.Outcome);
        Assert.Equal(VaultUnlockOutcome.TooSoon, tooSoon.Outcome);
        Assert.Equal(VaultUnlockOutcome.WrongPassword, second.Outcome);
        Assert.True(second.Wait > first.Wait);
        Assert.Equal([1, 2, 4, 8, 16, 32, 64, 128, 256, 300, 300], Enumerable.Range(1, 11).Select(count => (int)VaultStore.DelayAfter(count).TotalSeconds));

        // The delay is remembered by a new copy of the app too.
        using VaultStore restarted = vault.Reopen();
        Assert.Equal(VaultUnlockOutcome.TooSoon, restarted.Unlock(VaultFixture.Password).Outcome);
        vault.Time.Advance(second.Wait);
        Assert.Equal(VaultUnlockOutcome.Unlocked, restarted.Unlock(VaultFixture.Password).Outcome);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(70)]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(-20)]
    [InlineData(-1)]
    public void ChangingAnyByteMakesTheVaultRefuseToOpen(int offset)
    {
        vault.Create();
        vault.AddPassword("Fabrikam", "alex", "fake-secret-value-1");
        vault.Store.Lock();
        byte[] bytes = vault.Storage.Vault!;
        int position = offset < 0 ? bytes.Length + offset : offset;
        bytes[position] ^= 0x40;
        vault.Storage.Vault = bytes;

        VaultUnlockResult result = vault.Store.Unlock(VaultFixture.Password);

        Assert.NotEqual(VaultUnlockOutcome.Unlocked, result.Outcome);
        Assert.False(vault.Store.IsUnlocked);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(40)]
    [InlineData(120)]
    [InlineData(-1)]
    public void ATruncatedFileIsRefused(int keep)
    {
        vault.Create();
        vault.AddPassword("Fabrikam", "alex", "fake-secret-value-2");
        vault.Store.Lock();
        byte[] bytes = vault.Storage.Vault!;
        vault.Storage.Vault = bytes[..(keep < 0 ? bytes.Length + keep : keep)];

        VaultUnlockResult result = vault.Store.Unlock(VaultFixture.Password);

        Assert.Equal(VaultUnlockOutcome.Refused, result.Outcome);
        Assert.Contains(result.Error, new VaultFormatError?[] { VaultFormatError.Truncated, VaultFormatError.NotAVault, VaultFormatError.Damaged });
    }

    [Fact]
    public void AFileFromAnOlderOrUnknownVersionIsRefusedAsSuch()
    {
        vault.Create();
        vault.Store.Lock();
        byte[] bytes = vault.Storage.Vault!;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 0);
        vault.Storage.Vault = bytes;

        Assert.Equal(VaultFormatError.UnknownVersion, vault.Store.Unlock(VaultFixture.Password).Error);

        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 2);
        Assert.Equal(VaultFormatError.UnknownVersion, vault.Store.Unlock(VaultFixture.Password).Error);
    }

    [Theory]
    [InlineData(uint.MaxValue, 3u, 1u)]
    [InlineData(4u * 1024 * 1024, 3u, 1u)]
    [InlineData(1024u, 3u, 1u)]
    [InlineData(65536u, 2u, 1u)]
    [InlineData(65536u, 100_000u, 1u)]
    [InlineData(65536u, 3u, 4u)]
    public void HeaderSettingsOutsideTheLimitsAreRefusedBeforeAnyKeyDerivation(uint memoryKiB, uint passes, uint parallelism)
    {
        vault.Create();
        vault.Store.Lock();
        byte[] bytes = vault.Storage.Vault!;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(6), parallelism);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(MemoryOffset), memoryKiB);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(MemoryOffset + 4), passes);
        vault.Storage.Vault = bytes;

        Stopwatch watch = Stopwatch.StartNew();
        VaultUnlockResult result = vault.Store.Unlock(VaultFixture.Password);

        Assert.Equal(VaultUnlockOutcome.Refused, result.Outcome);
        Assert.Equal(VaultFormatError.SettingsOutOfRange, result.Error);
        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(200), $"Refusing took {watch.Elapsed}, so a derivation probably ran.");
        Assert.Throws<VaultFormatException>(() => VaultCrypto.DeriveFromPassword("anything at all", new byte[16], new KdfParameters(uint.MaxValue, 3)));
    }

    [Fact]
    public void AnItemCannotBeSwappedForAnotherOrForItsOwnOlderCopy()
    {
        vault.Create();
        VaultIndexEntry first = vault.AddPassword("First", "a", "fake-secret-first");
        VaultIndexEntry second = vault.AddPassword("Second", "b", "fake-secret-second");
        SealedItem olderFirst = VaultDocument.Read(vault.Storage.Vault!).Items[first.Id];

        using (VaultItem item = vault.Store.Open(first.Id))
        {
            item.SetField(VaultFieldNames.Password, VaultFieldKind.Secret, SecretText.FromString("fake-secret-changed"), vault.Time.GetUtcNow());
            vault.Store.Save(item);
        }

        vault.Store.Lock();
        byte[] current = vault.Storage.Vault!;

        VaultDocument swapped = VaultDocument.Read(current);
        (swapped.Items[first.Id], swapped.Items[second.Id]) = (swapped.Items[second.Id], swapped.Items[first.Id]);
        vault.Storage.Vault = swapped.ToBytes();
        Assert.Equal(VaultUnlockOutcome.Refused, vault.Store.Unlock(VaultFixture.Password).Outcome);

        VaultDocument rolledBack = VaultDocument.Read(current);
        rolledBack.Items[first.Id] = olderFirst;
        vault.Storage.Vault = rolledBack.ToBytes();
        Assert.Equal(VaultUnlockOutcome.Refused, vault.Store.Unlock(VaultFixture.Password).Outcome);

        VaultDocument relabelled = VaultDocument.Read(current);
        relabelled.Items[first.Id] = olderFirst with { Revision = relabelled.Items[first.Id].Revision };
        vault.Storage.Vault = relabelled.ToBytes();
        Assert.Equal(VaultUnlockOutcome.Refused, vault.Store.Unlock(VaultFixture.Password).Outcome);

        vault.Storage.Vault = current;
        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.Unlock(VaultFixture.Password).Outcome);
    }

    [Fact]
    public void AnOlderCopyOfTheWholeVaultIsReportedOnceAndAMissingStateIsReportedOnce()
    {
        vault.Create();
        byte[] old = vault.Storage.Vault!;
        vault.AddPassword("Newer", "a", "fake-secret-newer");
        vault.Store.Lock();
        vault.Storage.Vault = old;

        VaultUnlockResult rolledBack = vault.Store.Unlock(VaultFixture.Password);
        vault.Store.Lock();
        VaultUnlockResult again = vault.Store.Unlock(VaultFixture.Password);
        vault.Store.Lock();
        vault.Storage.State = null;
        VaultUnlockResult noState = vault.Store.Unlock(VaultFixture.Password);
        vault.Store.Lock();
        VaultUnlockResult afterwards = vault.Store.Unlock(VaultFixture.Password);

        Assert.Equal(VaultNotice.OlderThanLastSeen, rolledBack.Notice);
        Assert.Equal(VaultNotice.None, again.Notice);
        Assert.Equal(VaultUnlockOutcome.Unlocked, noState.Outcome);
        Assert.Equal(VaultNotice.StateMissing, noState.Notice);
        Assert.Equal(VaultNotice.None, afterwards.Notice);
    }

    [Fact]
    public void ChangingTheMasterPasswordRewrapsTheKeyWithoutEncryptingAnyItemAgain()
    {
        string recovery = vault.Create();
        VaultIndexEntry entry = vault.AddPassword("Kept", "a", "fake-secret-kept");
        byte[] sealedBefore = VaultDocument.Read(vault.Storage.Vault!).Items[entry.Id].Sealed;
        const string newPassword = "a new and longer master password";

        Assert.False(vault.Store.ChangePassword("wrong current password", newPassword));
        Assert.True(vault.Store.ChangePassword(VaultFixture.Password, newPassword));
        vault.Store.Lock();

        Assert.Equal(sealedBefore, VaultDocument.Read(vault.Storage.Vault!).Items[entry.Id].Sealed);
        Assert.Equal(VaultUnlockOutcome.WrongPassword, vault.Store.Unlock(VaultFixture.Password).Outcome);
        vault.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.Unlock(newPassword).Outcome);
        vault.Store.Lock();
        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.UnlockWithRecoveryKey(recovery).Outcome);
    }

    [Fact]
    public void TheRecoveryKeyIsTheOnlyOtherWayIn()
    {
        string recovery = vault.Create();
        vault.Store.Lock();
        byte[] parsed = RecoveryKey.Parse(recovery)!;

        Assert.Matches("^([A-Z2-7]{4}-){7}[A-Z2-7]{4}$", recovery);
        Assert.Equal(recovery, RecoveryKey.Format(parsed));
        Assert.Equal(parsed, RecoveryKey.Parse(recovery.ToLowerInvariant().Replace("-", " ", StringComparison.Ordinal)));
        Assert.Null(RecoveryKey.Parse(recovery[..^1]));
        Assert.Equal(VaultUnlockOutcome.WrongPassword, vault.Store.UnlockWithRecoveryKey(RecoveryKey.Format(RecoveryKey.Generate())).Outcome);
        vault.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.UnlockWithRecoveryKey(recovery).Outcome);
    }

    [Fact]
    public void AfterTheRecoveryKeyANewPasswordCanBeChosenAndOnlyThen()
    {
        string recovery = vault.Create();
        vault.Store.Lock();
        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.Unlock(VaultFixture.Password).Outcome);
        Assert.Throws<InvalidOperationException>(() => vault.Store.SetPasswordAfterRecovery("a brand new passphrase"));
        vault.Store.Lock();

        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.UnlockWithRecoveryKey(recovery).Outcome);
        Assert.Throws<ArgumentException>(() => vault.Store.SetPasswordAfterRecovery("too short"));
        vault.Store.SetPasswordAfterRecovery("a brand new passphrase");
        Assert.Throws<InvalidOperationException>(() => vault.Store.SetPasswordAfterRecovery("another new passphrase"));
        vault.Store.Lock();

        Assert.Equal(VaultUnlockOutcome.WrongPassword, vault.Store.Unlock(VaultFixture.Password).Outcome);
        vault.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.Unlock("a brand new passphrase").Outcome);
        vault.Store.Lock();
        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.UnlockWithRecoveryKey(recovery).Outcome);
    }

    [Fact]
    public void BackupsAreDescribedWithTheirItemCountsNewestFirst()
    {
        vault.Create();
        vault.AddPassword("One", "alex", "fake-secret-one");
        vault.Time.Advance(TimeSpan.FromMinutes(1));
        vault.AddPassword("Two", "alex", "fake-secret-two");
        vault.Time.Advance(TimeSpan.FromMinutes(1));
        vault.AddPassword("Three", "alex", "fake-secret-three");

        IReadOnlyList<(VaultBackupFile File, int ItemCount)> backups = vault.Store.DescribeBackups();

        Assert.Equal([2, 1, 0], backups.Select(backup => backup.ItemCount));
    }

    [Fact]
    public void SearchingTenThousandItemsIsInstant()
    {
        List<VaultIndexEntry> entries = [.. Enumerable.Range(0, 10_000).Select(index => new VaultIndexEntry
        {
            Id = Guid.NewGuid(),
            Type = (VaultItemType)(index % 5),
            Title = $"Service {index:D5} account",
            Subtitle = $"user{index}@example.test",
            Tags = index % 3 == 0 ? ["work", "cloud"] : ["home"],
            Favourite = index % 97 == 0
        })];

        VaultSearch.Find(entries, "warm up", null, null, false);
        Stopwatch watch = Stopwatch.StartNew();
        List<VaultIndexEntry> byWord = VaultSearch.Find(entries, "07777", null, null, false);
        List<VaultIndexEntry> byFilters = VaultSearch.Find(entries, "service", VaultItemType.AccessToken, "work", false);
        List<VaultIndexEntry> favourites = VaultSearch.Find(entries, string.Empty, null, null, true);
        watch.Stop();

        Assert.Single(byWord);
        Assert.All(byFilters, entry => Assert.True(entry.Type == VaultItemType.AccessToken && entry.Tags.Contains("work")));
        Assert.Equal(104, favourites.Count);
        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(50), $"Three searches over 10,000 items took {watch.Elapsed.TotalMilliseconds} ms.");
    }

    [Fact]
    public void LockingWipesTheKeyAndForgetsTheIndex()
    {
        vault.Create();
        vault.AddPassword("Gone after lock", "a", "fake-secret-lock");
        VaultSessionProbe probe = new VaultSessionProbe(vault.Store.Session!);

        vault.Store.Lock();

        Assert.False(vault.Store.IsUnlocked);
        Assert.Empty(probe.Session.Entries);
        Assert.Throws<ObjectDisposedException>(() => probe.Session.VaultKey());
        Assert.Throws<InvalidOperationException>(() => vault.Store.Open(Guid.NewGuid()));
    }

    public void Dispose()
    {
        vault.Dispose();
    }
    #endregion

    #region Static Methods
    private static bool Contains(byte[] haystack, string text)
    {
        return haystack.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(text)) >= 0 || haystack.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes(text)) >= 0;
    }
    #endregion

    private sealed record VaultSessionProbe(VaultSession Session);
}
