using Bastion.Core.Interfaces;
using Bastion.Core.Services;

namespace Bastion.Tests.Doubles;

/// <summary>
/// The reset log the app uses: a file that cannot be read is set aside and reported.
/// </summary>
public static class TestResets
{
    #region Static Methods
    public static IDataResetLog SetAside()
    {
        return new DataResetLog(true);
    }
    #endregion
}
