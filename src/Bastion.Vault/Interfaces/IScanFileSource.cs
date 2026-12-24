namespace Bastion.Vault.Interfaces;

/// <summary>
/// Files the exposed-secret scan may look at. The Windows implementation lists and reads
/// as the signed-in desktop user, does not follow links into other folders and opens
/// every file so a link is refused.
/// </summary>
public interface IScanFileSource
{
    public IEnumerable<(string Path, long Length)> Files(string root, CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="maximumBytes"/> of the file as text; null when it cannot be
    /// read or is a link.
    /// </summary>
    public string? ReadText(string path, string root, int maximumBytes);

    /// <summary>
    /// The whole file for "Move to vault", opened as the desktop user and refusing links.
    /// </summary>
    public Stream OpenFile(string path, string root);

    /// <summary>
    /// Deletes the original after it was moved into the vault. Returns null when it is
    /// gone, or why it could not be deleted.
    /// </summary>
    public string? Delete(string path, string root);
}
