using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Reports the process count a test sets.
/// </summary>
public sealed class FixedProcessCounter : IProcessCounter
{
    #region Properties
    public int Count { get; set; }
    #endregion

    #region Public Methods
    public int CountProcesses()
    {
        return Count;
    }
    #endregion
}
