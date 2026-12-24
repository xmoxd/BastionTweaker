namespace Bastion.Vault.Interfaces;

/// <summary>
/// A file being written that takes its place only when <see cref="Commit"/> is called.
/// Disposing it without committing removes what was written.
/// </summary>
public interface IPendingFile : IDisposable
{
    public Stream Stream { get; }

    public void Commit();
}
