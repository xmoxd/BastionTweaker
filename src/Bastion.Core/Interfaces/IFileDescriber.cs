using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

public interface IFileDescriber
{
    /// <summary>
    /// The file's description and company, or null when it is missing or has none.
    /// </summary>
    public FileDescription? Describe(string path);
}
