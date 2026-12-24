using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Describes the program paths a test lists, and no others.
/// </summary>
public sealed class FixedFileDescriber : IFileDescriber
{
    #region Properties
    public Dictionary<string, FileDescription> Descriptions { get; } = new Dictionary<string, FileDescription>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Public Methods
    public FileDescription? Describe(string path)
    {
        return Descriptions.GetValueOrDefault(path);
    }
    #endregion
}
