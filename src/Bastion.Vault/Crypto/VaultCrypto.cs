using System.Security.Cryptography;
using System.Text;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using NSec.Cryptography;

namespace Bastion.Vault.Crypto;

/// <summary>
/// Every cryptographic step the vault takes, each one a libsodium primitive through NSec:
/// Argon2id for the master password, HKDF-SHA256 for keys made from other secrets, and
/// XChaCha20-Poly1305 with a fresh random 24-byte nonce for everything encrypted. Keys
/// live in NSec <see cref="Key"/> objects, which keep them in libsodium's guarded memory
/// and wipe it when disposed. Nothing here is invented: the only construction is the
/// published STREAM layout in <see cref="AttachmentCipher"/>.
/// </summary>
public static class VaultCrypto
{
    #region Constants
    public const int KeySize = 32;
    public const int NonceSize = 24;
    public const int TagSize = 16;
    public const int WrappedKeySize = NonceSize + KeySize + TagSize;
    #endregion

    #region Static Fields
    private static readonly AeadAlgorithm aead = AeadAlgorithm.XChaCha20Poly1305;
    private static readonly KeyDerivationAlgorithm hkdf = KeyDerivationAlgorithm.HkdfSha256;
    #endregion

    #region Static Properties
    public static AeadAlgorithm Aead
    {
        get
        {
            return aead;
        }
    }
    #endregion

    #region Static Methods
    public static byte[] RandomBytes(int count)
    {
        return RandomNumberGenerator.GetBytes(count);
    }

    /// <summary>
    /// A new random 256-bit key. It may be exported only so it can be wrapped.
    /// </summary>
    public static Key CreateKey()
    {
        return new Key(aead, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport });
    }

    /// <summary>
    /// Argon2id of the password's UTF-8 bytes, normalised to Unicode form C so the same
    /// password typed on another keyboard layout gives the same key. The settings are
    /// checked against the fixed limits first.
    /// </summary>
    public static Key DeriveFromPassword(ReadOnlySpan<char> password, ReadOnlySpan<byte> salt, KdfParameters parameters)
    {
        parameters.Validate(VaultLimits.Parallelism);

        if (salt.Length != VaultLimits.SaltLength)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

        string normalized = password.IsNormalized(NormalizationForm.FormC) ? string.Empty : new string(password).Normalize(NormalizationForm.FormC);
        ReadOnlySpan<char> text = normalized.Length > 0 ? normalized.AsSpan() : password;
        byte[] bytes = new byte[Encoding.UTF8.GetMaxByteCount(text.Length)];

        try
        {
            int count = Encoding.UTF8.GetBytes(text, bytes);
            Argon2Parameters argon = new Argon2Parameters { DegreeOfParallelism = (int)VaultLimits.Parallelism, MemorySize = parameters.MemoryKiB, NumberOfPasses = parameters.Passes };
            PasswordBasedKeyDerivationAlgorithm algorithm = PasswordBasedKeyDerivationAlgorithm.Argon2id(in argon);
            return algorithm.DeriveKey(bytes.AsSpan(0, count), salt, aead, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.None });
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>
    /// HKDF-SHA256 of a high-entropy secret (the recovery key, a Windows Hello signature)
    /// into a 256-bit key for one purpose, named by <paramref name="info"/>.
    /// </summary>
    public static Key DeriveFromSecret(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> info)
    {
        using SharedSecret shared = SharedSecret.Import(secret, SharedSecretBlobFormat.RawSharedSecret, new SharedSecretCreationParameters { ExportPolicy = KeyExportPolicies.None });
        return hkdf.DeriveKey(shared, salt, info, aead, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.None });
    }

    /// <summary>
    /// Encrypts with a fresh random nonce; the result is nonce ‖ ciphertext ‖ tag.
    /// </summary>
    public static byte[] Seal(Key key, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> plaintext)
    {
        byte[] sealedBytes = new byte[NonceSize + plaintext.Length + TagSize];
        Span<byte> nonce = sealedBytes.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        aead.Encrypt(key, nonce, associatedData, plaintext, sealedBytes.AsSpan(NonceSize));
        return sealedBytes;
    }

    /// <summary>
    /// Decrypts what <see cref="Seal"/> made. A wrong key, changed bytes or different
    /// associated data all fail the same way: null. The caller zeroes the plaintext.
    /// </summary>
    public static byte[]? Open(Key key, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> sealedBytes)
    {
        if (sealedBytes.Length < NonceSize + TagSize)
            return null;

        byte[] plaintext = new byte[sealedBytes.Length - NonceSize - TagSize];

        if (aead.Decrypt(key, sealedBytes[..NonceSize], associatedData, sealedBytes[NonceSize..], plaintext))
            return plaintext;

        return null;
    }

    /// <summary>
    /// Seals <paramref name="key"/> under <paramref name="wrappingKey"/>. The raw key bytes
    /// exist only in a pinned buffer for the moment of encryption and are zeroed after.
    /// </summary>
    public static byte[] WrapKey(Key wrappingKey, Key key, ReadOnlySpan<byte> associatedData)
    {
        byte[] raw = GC.AllocateArray<byte>(KeySize, pinned: true);

        try
        {
            if (!key.TryExport(KeyBlobFormat.RawSymmetricKey, raw, out int written) || written != KeySize)
                throw new CryptographicException("The key could not be wrapped.");

            return Seal(wrappingKey, associatedData, raw);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    /// <summary>
    /// The key sealed by <see cref="WrapKey"/>, or null when the wrapping key or the
    /// associated data is not the one it was sealed with.
    /// </summary>
    public static Key? UnwrapKey(Key wrappingKey, ReadOnlySpan<byte> wrapped, ReadOnlySpan<byte> associatedData)
    {
        if (wrapped.Length != WrappedKeySize)
            return null;

        byte[] raw = GC.AllocateArray<byte>(KeySize, pinned: true);

        try
        {
            if (!aead.Decrypt(wrappingKey, wrapped[..NonceSize], associatedData, wrapped[NonceSize..], raw))
                return null;

            return Key.Import(aead, raw, KeyBlobFormat.RawSymmetricKey, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport });
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }
    #endregion
}
