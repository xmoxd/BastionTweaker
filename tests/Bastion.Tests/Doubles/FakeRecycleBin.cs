using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Stands in for the Recycle Bin, so no test ever reads or empties the real one. It is empty
/// unless a test fills it, and counts how often it was emptied.
/// </summary>
public sealed class FakeRecycleBin : IRecycleBin
{
    #region Properties
    public RecycleBinUsage Usage { get; set; } = new RecycleBinUsage();

    public int EmptyCount { get; private set; }
    #endregion

    #region Public Methods
    public RecycleBinUsage? Query()
    {
        return Usage;
    }

    public void Empty()
    {
        EmptyCount++;
        Usage = new RecycleBinUsage();
    }
    #endregion
}
