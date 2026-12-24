using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Reports a fixed elevation state, so agent tests do not depend on how the test
/// runner was started.
/// </summary>
public sealed class FixedElevationService : IElevationService
{
    #region Fields
    private readonly bool isElevated;
    #endregion

    public FixedElevationService(bool isElevated)
    {
        this.isElevated = isElevated;
    }

    #region Public Methods
    public bool IsProcessElevated()
    {
        return isElevated;
    }
    #endregion
}
