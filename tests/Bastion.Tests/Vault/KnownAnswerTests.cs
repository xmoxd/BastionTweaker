using System.Text;
using Bastion.Vault.Crypto;
using NSec.Cryptography;

namespace Bastion.Tests.Vault;

/// <summary>
/// Published test vectors for every primitive the vault uses. libsodium's Argon2id takes
/// only 16-byte salts and one lane, so the RFC 9106 vector (four lanes, a secret and
/// associated data) and the reference implementation's vector (an 8-byte salt) are checked
/// against an independent implementation written from the RFC, and libsodium is then
/// checked against that implementation for the settings the vault uses.
/// </summary>
public sealed class KnownAnswerTests
{
    #region Public Methods
    [Fact]
    public void Blake2bMatchesRfc7693AppendixA()
    {
        byte[] hash = ReferenceArgon2.Blake2b("abc"u8, 64);

        Assert.Equal("ba80a53f981c4d0d6a2797b69f12f6e94c212f14685ac4b74b12bb6fdbffa2d17d87c5392aab792dc252d5de4533cc9518d38aa8dbf1925ab92386edd4009923", Convert.ToHexStringLower(hash));
    }

    [Fact]
    public void TheReferenceArgon2idMatchesRfc9106Section53()
    {
        byte[] password = Enumerable.Repeat((byte)0x01, 32).ToArray();
        byte[] salt = Enumerable.Repeat((byte)0x02, 16).ToArray();
        byte[] secret = Enumerable.Repeat((byte)0x03, 8).ToArray();
        byte[] associated = Enumerable.Repeat((byte)0x04, 12).ToArray();

        byte[] tag = ReferenceArgon2.Argon2id(password, salt, secret, associated, 4, 32, 3, 32);

        Assert.Equal("0d640df58d78766c08c037a34a8b53c9d01ef0452d75b65eb52520e96b01e659", Convert.ToHexStringLower(tag));
    }

    [Fact]
    public void TheReferenceArgon2idMatchesThePhcReferenceVector()
    {
        // phc-winner-argon2 src/test.c: Argon2id v1.3, t=2, m=2^16, p=1, "password", "somesalt".
        byte[] tag = ReferenceArgon2.Argon2id("password"u8, "somesalt"u8, [], [], 1, 65536, 2, 32);

        Assert.Equal("09316115d5cf24ed5a15a31a3ba326e5cf32edc24702987c02b6566f61913cf7", Convert.ToHexStringLower(tag));
    }

    [Theory]
    [InlineData("correct horse battery staple", 65536u, 3u)]
    [InlineData("Ünïcödé pässwörd ✓ 12", 65536u, 4u)]
    public void LibsodiumArgon2idMatchesTheReferenceForTheVaultsSettings(string password, uint memoryKiB, uint passes)
    {
        byte[] salt = Convert.FromHexString("000102030405060708090a0b0c0d0e0f");
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        Argon2Parameters parameters = new Argon2Parameters { DegreeOfParallelism = 1, MemorySize = memoryKiB, NumberOfPasses = passes };
        byte[] fromLibsodium = new byte[32];

        PasswordBasedKeyDerivationAlgorithm.Argon2id(in parameters).DeriveBytes(passwordBytes, salt, fromLibsodium);

        Assert.Equal(ReferenceArgon2.Argon2id(passwordBytes, salt, [], [], 1, (int)memoryKiB, (int)passes, 32), fromLibsodium);
    }

    [Fact]
    public void XChaCha20Poly1305MatchesDraftIrtfCfrgXChaChaA31()
    {
        byte[] plaintext = "Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it."u8.ToArray();
        byte[] associated = Convert.FromHexString("50515253c0c1c2c3c4c5c6c7");
        byte[] keyBytes = Convert.FromHexString("808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f");
        byte[] nonce = Convert.FromHexString("404142434445464748494a4b4c4d4e4f5051525354555657");
        const string expectedCiphertext = "bd6d179d3e83d43b9576579493c0e939572a1700252bfaccbed2902c21396cbb731c7f1b0b4aa6440bf3a82f4eda7e39ae64c6708c54c216cb96b72e1213b4522f8c9ba40db5d945b11b69b982c1bb9e3f3fac2bc369488f76b2383565d3fff921f9664c97637da9768812f615c68b13b52e";
        const string expectedTag = "c0875924c1c7987947deafd8780acf49";

        using Key key = Key.Import(AeadAlgorithm.XChaCha20Poly1305, keyBytes, KeyBlobFormat.RawSymmetricKey);
        byte[] sealedBytes = AeadAlgorithm.XChaCha20Poly1305.Encrypt(key, nonce, associated, plaintext);

        Assert.Equal(expectedCiphertext + expectedTag, Convert.ToHexStringLower(sealedBytes));
        Assert.Equal(plaintext, AeadAlgorithm.XChaCha20Poly1305.Decrypt(key, nonce, associated, sealedBytes));
    }

    [Fact]
    public void HkdfSha256MatchesRfc5869TestCase1()
    {
        byte[] ikm = Enumerable.Repeat((byte)0x0b, 22).ToArray();
        byte[] salt = Convert.FromHexString("000102030405060708090a0b0c");
        byte[] info = Convert.FromHexString("f0f1f2f3f4f5f6f7f8f9");

        using SharedSecret secret = SharedSecret.Import(ikm, SharedSecretBlobFormat.RawSharedSecret);
        byte[] okm = KeyDerivationAlgorithm.HkdfSha256.DeriveBytes(secret, salt, info, 42);

        Assert.Equal("3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf34007208d5b887185865", Convert.ToHexStringLower(okm));
    }

    [Fact]
    public void TheVaultUsesTheseSameAlgorithms()
    {
        Assert.Same(AeadAlgorithm.XChaCha20Poly1305, VaultCrypto.Aead);
        Assert.Equal(24, VaultCrypto.Aead.NonceSize);
        Assert.Equal(32, VaultCrypto.Aead.KeySize);
    }
    #endregion
}
