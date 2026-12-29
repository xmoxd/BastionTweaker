namespace Bastion.Core.Interfaces;

/// <summary>
/// Starts a checked setup program without its windows. The setup program closes Bastion,
/// installs and opens Bastion again.
/// </summary>
public interface ISetupLauncher
{
    /// <summary>
    /// Throws <see cref="Exceptions.UpdateException"/> when the setup program does not start.
    /// </summary>
    public void Start(string setupPath);
}
