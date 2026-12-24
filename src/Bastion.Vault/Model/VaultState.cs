namespace Bastion.Vault.Model;

/// <summary>
/// What Bastion remembers about the vault outside it: the highest generation it has
/// seen, to notice an older copy put back, and the wrong passwords in a row.
/// </summary>
public sealed record VaultState
{
    public Guid VaultId { get; init; }

    public ulong HighestGeneration { get; init; }

    public int FailedAttempts { get; init; }

    public DateTimeOffset? LastFailureAt { get; init; }
}
