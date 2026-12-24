namespace Bastion.Vault.Format;

/// <summary>
/// Fixed limits every vault, backup and export header is checked against before any key
/// derivation runs, so a file cannot ask Argon2id for an unbounded amount of memory or
/// time, or make Bastion read fields of absurd lengths.
/// </summary>
public static class VaultLimits
{
    #region Constants
    public const ushort FormatVersion = 1;
    public const int SaltLength = 16;
    public const int IdLength = 16;
    public const uint MinimumMemoryKiB = 64 * 1024;
    public const uint MaximumMemoryKiB = 1024 * 1024;
    public const uint MinimumPasses = 3;
    public const uint MaximumPasses = 32;
    public const uint Parallelism = 1;
    public const int MaximumIndexBytes = 64 * 1024 * 1024;
    public const int MaximumVaultBytes = 1024 * 1024 * 1024;
    public const int MaximumItemBytes = 16 * 1024 * 1024;
    public const int MaximumItemCount = 100_000;
    public const int AttachmentChunkSize = 64 * 1024;
    public const int MaximumTitleLength = 500;
    public const int MaximumTextLength = 1024 * 1024;
    public const int MaximumFieldCount = 200;
    public const int MaximumHistoryCount = 50;
    public const int MaximumTagCount = 50;
    public const int MaximumAttachmentCount = 50;
    public const long MaximumAttachmentBytes = 4L * 1024 * 1024 * 1024;
    public const int MasterPasswordMinimumLength = 12;
    #endregion
}
