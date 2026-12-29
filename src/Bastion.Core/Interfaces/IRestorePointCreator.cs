namespace Bastion.Core.Interfaces;

/// <summary>
/// Makes a System Restore point.
/// </summary>
public interface IRestorePointCreator
{
    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> with the reason when the restore
    /// point could not be made, for example because System Protection is off.
    /// </summary>
    public Task CreateAsync(string description, CancellationToken cancellationToken);
}
