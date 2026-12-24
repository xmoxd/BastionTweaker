namespace Bastion.Core.Interfaces;

/// <summary>
/// The folders of the antivirus products registered with Windows Security.
/// </summary>
public interface ISecurityProductSource
{
    public IReadOnlyList<string> GetProductFolders();
}
